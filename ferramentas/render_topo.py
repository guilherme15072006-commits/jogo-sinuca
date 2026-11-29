"""
Renderiza modelos do Ateliê vistos de cima (câmera ortográfica) para virar a arte 2D do jogo.

    blender -b -P render_topo.py -- mesa  <mesa_sinuca.glb> <saida.png> [--amostras 160] [--largura 4096]
    blender -b -P render_topo.py -- taco  <taco_sinuca.glb> <saida.png>

Mesa: o comprimento da mesa (eixo Y do modelo = Y do campo no jogo) fica na HORIZONTAL da imagem, o centro do campo
no centro da imagem, e a escala é exata: ESCALA_ORTO metros na largura da imagem (o jogo usa pixels por metro =
largura / ESCALA_ORTO). Marcas do pano (linha de fundo, D e marcas das bolas) saem das mesmas medidas da EspecMesa.
Fundo transparente: na Unity a mesa fica sobre o fundo escuro do salão.
"""
import math
import sys

import bpy
from mathutils import Vector

ESCALA_ORTO = 3.2          # metros na largura da imagem da mesa
ALTURA_PANO = 0.80

# EspecMesa (mesmos números do jogo)
COMP, LARG = 2.54, 1.27
FRACAO_LINHA_FUNDO, FRACAO_RAIO_D, FRACAO_PRETA = .2065, .1642, .0908


def args():
    a = sys.argv[sys.argv.index('--') + 1:]
    op = {'amostras': 160, 'largura': 4096}
    pos = []
    i = 0
    while i < len(a):
        if a[i].startswith('--'):
            op[a[i][2:]] = int(a[i + 1]); i += 2
        else:
            pos.append(a[i]); i += 1
    return pos, op


def limpar():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.use_denoising = True
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'AgX'
    try:
        sc.view_settings.look = 'AgX - Medium High Contrast'
    except TypeError:
        pass
    w = bpy.data.worlds.new('mundo')
    w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (.035, .03, .025, 1)
    w.node_tree.nodes['Background'].inputs["Strength"].default_value = .25
    sc.world = w
    return sc


def pano_bonito():
    """Pano de lã: verde com manchas suaves, fibra no relevo e brilho de veludo (sheen)."""
    m = bpy.data.materials.new('pano_render')
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    tc = nt.nodes.new('ShaderNodeTexCoord')
    manchas = nt.nodes.new('ShaderNodeTexNoise')
    manchas.inputs['Scale'].default_value = 3.0
    manchas.inputs['Detail'].default_value = 4
    nt.links.new(tc.outputs['Object'], manchas.inputs['Vector'])
    rampa = nt.nodes.new('ShaderNodeValToRGB')
    rampa.color_ramp.elements[0].color = (.018, .19, .07, 1)
    rampa.color_ramp.elements[1].color = (.03, .25, .095, 1)
    nt.links.new(manchas.outputs['Fac'], rampa.inputs['Fac'])
    nt.links.new(rampa.outputs['Color'], b.inputs['Base Color'])
    fibra = nt.nodes.new('ShaderNodeTexNoise')
    fibra.inputs['Scale'].default_value = 1400.0
    fibra.inputs['Detail'].default_value = 2
    nt.links.new(tc.outputs['Object'], fibra.inputs['Vector'])
    bump = nt.nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = .25
    bump.inputs['Distance'].default_value = .0004
    nt.links.new(fibra.outputs['Fac'], bump.inputs['Height'])
    nt.links.new(bump.outputs['Normal'], b.inputs['Normal'])
    b.inputs['Roughness'].default_value = .88
    for nome, v in (('Sheen Weight', .6), ('Sheen Roughness', .35)):
        if nome in b.inputs:
            b.inputs[nome].default_value = v
    if 'Sheen Tint' in b.inputs:
        b.inputs['Sheen Tint'].default_value = (.55, .8, .6, 1)
    return m


def giz():
    m = bpy.data.materials.new('marcas')
    m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (.55, .6, .55, 1)
    b.inputs['Roughness'].default_value = .9
    return m


def marcas(z):
    """Linha de fundo, D e marcas das bolas desenhadas no pano (mesmas medidas da EspecMesa)."""
    mat = giz()
    y_fundo = -COMP / 2 + FRACAO_LINHA_FUNDO * COMP
    raio_d = FRACAO_RAIO_D * LARG
    pts = [(-LARG / 2, y_fundo), (LARG / 2, y_fundo)]
    curvas = [pts, [(math.cos(math.pi + math.pi * i / 48) * raio_d, y_fundo + math.sin(math.pi + math.pi * i / 48) * raio_d)
                    for i in range(49)]]
    for k, c in enumerate(curvas):
        cd = bpy.data.curves.new(f'linha{k}', 'CURVE')
        cd.dimensions = '3D'
        cd.bevel_depth = .0011
        sp = cd.splines.new('POLY')
        sp.points.add(len(c) - 1)
        for p, (x, y) in zip(sp.points, c):
            p.co = (x, y, z, 1)
        ob = bpy.data.objects.new(f'linha{k}', cd)
        ob.data.materials.append(mat)
        bpy.context.scene.collection.objects.link(ob)
    marcas_xy = [(LARG / 4, COMP / 4), (raio_d, y_fundo), (-raio_d, y_fundo), (0, y_fundo), (0, 0), (0, COMP / 4),
                 (0, COMP / 2 - FRACAO_PRETA * COMP)]
    for x, y in marcas_xy:
        bpy.ops.mesh.primitive_cylinder_add(radius=.0045, depth=.0004, location=(x, y, z))
        bpy.context.object.data.materials.append(mat)


def luzes_salao():
    """Três 'cúpulas' (luzes de área quentes) ao longo da mesa, como a luminária do salão."""
    for y in (-.8, 0, .8):
        ld = bpy.data.lights.new(f'cupula{y}', 'AREA')
        ld.shape = 'DISK'
        ld.size = .38
        ld.energy = 18
        ld.color = (1, .93, .82)
        ob = bpy.data.objects.new(f'cupula{y}', ld)
        ob.location = (0, y, ALTURA_PANO + 1.0)
        bpy.context.scene.collection.objects.link(ob)
    # preenchimento fraco para a madeira não sumir no preto
    ld = bpy.data.lights.new('preenche', 'AREA')
    ld.size = 4
    ld.energy = 6
    ob = bpy.data.objects.new('preenche', ld)
    ob.location = (0, 0, ALTURA_PANO + 3)
    bpy.context.scene.collection.objects.link(ob)


def camera(sc, alvo_z, escala, largura_px, altura_px, horizontal_y=True):
    cd = bpy.data.cameras.new('cam')
    cd.type = 'ORTHO'
    cd.ortho_scale = escala
    ob = bpy.data.objects.new('cam', cd)
    ob.location = (0, 0, alvo_z + 3)
    # olhando para baixo; girada 90° para o Y do modelo ficar na horizontal da imagem
    ob.rotation_euler = (0, 0, math.radians(90) if horizontal_y else 0)
    sc.collection.objects.link(ob)
    sc.camera = ob
    sc.render.resolution_x, sc.render.resolution_y = largura_px, altura_px
    sc.render.resolution_percentage = 100


def mesa(glb, saida, op):
    sc = limpar()
    bpy.ops.import_scene.gltf(filepath=glb)
    pano = pano_bonito()
    for ob in sc.objects:
        if ob.type != 'MESH':
            continue
        for s in ob.material_slots:
            if s.material and 'pano' in s.material.name:
                s.material = pano
    marcas(ALTURA_PANO + .0003)
    luzes_salao()
    w = op['largura']
    h = int(w * 9 / 16)
    camera(sc, ALTURA_PANO, ESCALA_ORTO, w, h)
    sc.cycles.samples = op['amostras']
    sc.render.filepath = saida
    bpy.ops.render.render(write_still=True)
    print(f'[topo] mesa → {saida}  ({w}x{h}, {w / ESCALA_ORTO:.1f} px/m)')


def taco(glb, saida, op):
    """Taco deitado ao longo de X (ponteira em +X), visto de cima. Imagem 4096 x 128."""
    sc = limpar()
    bpy.ops.import_scene.gltf(filepath=glb)
    raiz = [o for o in sc.objects if o.parent is None]
    for o in raiz:
        # o modelo está em pé (ponteira para cima): deita com a ponteira para +X e centraliza
        # (o importador de glTF usa quaternion: sem trocar o modo, a rotação em euler é ignorada)
        o.rotation_mode = 'XYZ'
        o.rotation_euler = (0, math.radians(90), 0)
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in sc.objects if o.type == 'MESH' for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    for o in raiz:
        o.location -= (lo + hi) / 2
    comp = hi.x - lo.x
    for y in (-.5, .5):
        ld = bpy.data.lights.new(f'l{y}', 'AREA')
        ld.size = 1.5
        ld.energy = 60
        ob = bpy.data.objects.new(f'l{y}', ld)
        ob.location = (0, y, 1)
        sc.collection.objects.link(ob)
    escala = comp * 1.01
    camera(sc, 0, escala, 4096, 128, horizontal_y=False)
    sc.cycles.samples = op['amostras']
    sc.render.filepath = saida
    bpy.ops.render.render(write_still=True)
    print(f'[topo] taco → {saida}  (comprimento {comp:.3f} m em 4096 px, {4096 / escala:.1f} px/m)')


if __name__ == '__main__':
    pos, op = args()
    {'mesa': mesa, 'taco': taco}[pos[0]](pos[1], pos[2], op)
