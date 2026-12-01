"""
Prévia do placar fora da Unity: a mesma matemática dos shaders Sinuca/UIBola e Sinuca/UIAnel, em numpy, com o atlas de
números do jogo. Serve para conferir o visual das bolinhas (lisa, listrada, fantasma, aro dourado, rolando) e do relógio
sem abrir o editor.

    python ferramentas/previa_placar.py [saida.png]
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

RAIZ = Path(__file__).resolve().parents[1]
ATLAS = np.asarray(Image.open(RAIZ / "SinucaAAA/Assets/Sinuca/Arte2D/numeros.png").convert("RGBA"), dtype=np.float32) / 255

CORES_BOLA8 = [(.95, .94, .89), (.98, .76, .12), (.12, .32, .78), (.86, .16, .14), (.44, .22, .62), (.98, .48, .12),
               (.1, .55, .3), (.52, .12, .14), (.06, .06, .07)]
CORES_SINUCA = [(.95, .94, .89), (.82, .1, .1), (.98, .78, .12), (.08, .5, .24), (.42, .22, .1), (.1, .26, .72),
                (.98, .55, .68), (.06, .06, .07)]


def amostra(uv):
    """tex2D bilinear simples no atlas (uv 0..1, origem embaixo como na Unity)."""
    h, w = ATLAS.shape[:2]
    x = np.clip(uv[..., 0] * (w - 1), 0, w - 1)
    y = np.clip((1 - uv[..., 1]) * (h - 1), 0, h - 1)
    x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int)
    x1, y1 = np.minimum(x0 + 1, w - 1), np.minimum(y0 + 1, h - 1)
    fx, fy = (x - x0)[..., None], (y - y0)[..., None]
    a = ATLAS[y0, x0] * (1 - fx) + ATLAS[y0, x1] * fx
    b = ATLAS[y1, x0] * (1 - fx) + ATLAS[y1, x1] * fx
    return a * (1 - fy) + b * fy


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a + 1e-9), 0, 1)
    return t * t * (3 - 2 * t)


def bola(tam, cor, numero, listrada=False, giro=(0.0, 0.32), apagada=0.0, anel=0.0,
         circulo=0.8, faixa=0.52, cor_anel=(0.96, 0.84, 0.48)):
    """Port de Sinuca/UIBola.frag. Devolve RGBA float (tam × tam)."""
    s = np.linspace(-1, 1, tam)
    ux, uy = np.meshgrid(s, -s)                      # y para cima
    RB = 0.84
    qx, qy = ux / RB, uy / RB
    r = np.sqrt(qx ** 2 + qy ** 2)
    aa = 2.5 / tam
    # sombra
    sx, sy = (ux - 0.06) / (RB * 1.02), (uy + 0.1) / (RB * 1.02)
    sombra = (1 - smoothstep(0.55, 1.08, np.sqrt(sx ** 2 + sy ** 2))) * 0.45 * (1 - apagada * 0.7)
    anel_m = anel * (1 - smoothstep(0.0, aa * 2 + 0.05, np.abs(r - 1.1) - 0.035))
    dentro = 1 - smoothstep(1 - aa, 1, r)
    nz = np.sqrt(np.clip(1 - r * r, 0, 1))
    # Girar: desfaz inclinação (x) e depois rolamento (y)
    ci, si = np.cos(giro[1]), np.sin(giro[1])
    ny_, nz_ = ci * qy + si * nz, -si * qy + ci * nz
    cr, sr = np.cos(giro[0]), np.sin(giro[0])
    px, py, pz = cr * qx - sr * nz_, ny_, sr * qx + cr * nz_
    branco = np.array([0.96, 0.95, 0.91])
    c = np.broadcast_to(np.array(cor), qx.shape + (3,)).copy()
    az = np.abs(pz)
    b = 2.0 / tam
    if listrada:
        c = c + (branco - c) * smoothstep(faixa - b, faixa + b, az)[..., None]
    if numero > 0:
        noc = smoothstep(circulo - b, circulo + b, az)
        c = c + (branco - c) * noc[..., None]
        ss = np.sqrt(1 - circulo * circulo)
        sg = np.sign(pz)
        tq = np.stack([px * sg / ss, py * sg / ss], -1)
        uv = np.clip(tq * 0.5 * 0.92 + 0.5, 0, 1)
        k = round(numero)
        cel = np.array([k % 4, 3 - k // 4], dtype=np.float32)
        num = amostra((cel + uv) / 4)
        c = c + (num[..., :3] - c) * (num[..., 3] * noc)[..., None]
    L = np.array([-0.35, 0.45, 1.0]); L /= np.linalg.norm(L)
    nd = qx * L[0] + qy * L[1] + nz * L[2]
    dif = np.clip(nd * 0.6 + 0.45, 0, 1)
    H = L + np.array([0, 0, 1.0]); H /= np.linalg.norm(H)
    nh = np.clip(qx * H[0] + qy * H[1] + nz * H[2], 0, 1)
    esp = nh ** 70 * 0.7 + nh ** 8 * 0.06
    c = c * (0.32 + 0.72 * dif)[..., None] + esp[..., None]
    c = c * (1 + (0.72 - 1) * smoothstep(0.75, 1, r))[..., None]
    lum = (c * np.array([0.3, 0.59, 0.11])).sum(-1)
    cont = smoothstep(0.86, 0.95, r)
    fant = np.stack([lum] * 3, -1) * 0.35
    fant = fant + (np.array([0.9, 0.88, 0.8]) * 0.55 - fant) * cont[..., None]
    c = c + (fant - c) * apagada
    alfa = dentro * (1 + (0.28 + (0.7 - 0.28) * cont - 1) * apagada)
    alfa = np.where(r < 1, alfa, 0)
    a = alfa + sombra * (1 - alfa)
    final = c * alfa[..., None] / np.maximum(a, 1e-4)[..., None]
    final = final + (np.array(cor_anel) - final) * anel_m[..., None]
    a = np.maximum(a, anel_m * 0.9)
    return np.concatenate([np.clip(final, 0, 1), a[..., None]], -1)


def relogio(tam, progresso, cor, pulso=0.0, espessura=0.14):
    """Port de Sinuca/UIAnel.frag."""
    s = np.linspace(-1, 1, tam)
    ux, uy = np.meshgrid(s, -s)
    r = np.sqrt(ux ** 2 + uy ** 2)
    esp = espessura * (1 + 0.35 * pulso)
    meio = 0.98 - esp * 0.5
    aa = 2.4 / tam
    no = 1 - smoothstep(esp * 0.5 - aa, esp * 0.5, np.abs(r - meio))
    ang = (np.arctan2(ux, uy) / (2 * np.pi)) % 1.0
    ab = 1.5 / tam
    aceso = 1 - smoothstep(progresso - ab, progresso + ab, ang)
    fim = meio * np.array([np.sin(progresso * 2 * np.pi), np.cos(progresso * 2 * np.pi)])
    pontas = np.maximum(1 - smoothstep(esp * .5 - aa, esp * .5, np.hypot(ux, uy - meio)),
                        1 - smoothstep(esp * .5 - aa, esp * .5, np.hypot(ux - fim[0], uy - fim[1])))
    aceso = np.maximum(aceso * no, pontas) if progresso > 0.002 else aceso * 0
    brilho = (1 - smoothstep(0, esp * 1.6, np.hypot(ux - fim[0], uy - fim[1]))) * 0.6
    c = np.broadcast_to(np.array(cor), ux.shape + (3,)).copy()
    c = c + (1 - c) * (brilho * 0.5 + pulso * 0.15)[..., None]
    trilho_a = 0.12 * no
    out_c = np.ones(ux.shape + (3,)) * (1 - aceso[..., None]) + c * aceso[..., None]
    a = np.maximum(trilho_a, aceso)
    return np.concatenate([out_c, a[..., None]], -1)


def colar(fundo, rgba, x, y):
    h, w = rgba.shape[:2]
    reg = fundo[y:y + h, x:x + w]
    a = rgba[..., 3:4]
    reg[...] = reg * (1 - a) + rgba[..., :3] * a


def painel(img, caixa, raio, ouro=False):
    d = ImageDraw.Draw(img, "RGBA")
    d.rounded_rectangle(caixa, raio, fill=(255, 255, 255, 18), outline=(245, 215, 122, 200) if ouro else (255, 255, 255, 40), width=2)


def centro(arr, rgba, cx, cy):
    """Cola com o centro em (cx, cy) (como o anchoredPosition com pivô no meio)."""
    h, w = rgba.shape[:2]
    colar(arr, rgba, int(round(cx - w / 2)), int(round(cy - h / 2)))


def placar(base, oy, modo, fontes):
    """Desenha um placar com as medidas do Jogo2D.Placar.cs (referência 1920×1080; aqui só a faixa de cima)."""
    fonte, peq, grande = fontes
    X0 = 30                        # placar de 1240 começando em x = 30
    d = ImageDraw.Draw(base, "RGBA")
    painel(base, (X0, oy + 6, X0 + 1240, oy + 104), 49)
    painel(base, (X0 + 6, oy + 12, X0 + 546, oy + 98), 43, ouro=True)            # lado 0 (você, da vez)
    painel(base, (X0 + 1240 - 546, oy + 12, X0 + 1234, oy + 98), 43)             # lado 1
    if modo == "bola8":
        painel(base, (X0 + 620 - 320, oy + 110, X0 + 620 + 320, oy + 156), 23)   # trilho
    return X0


def main():
    saida = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("previa_placar.png")
    W, H = 1300, 640
    yy, xx = np.mgrid[0:H, 0:W]
    fundo = np.zeros((H, W, 3))
    fundo[..., 0] = 0.05 + 0.03 * np.sin(xx / 210)
    fundo[..., 1] = 0.28 + 0.06 * np.cos(yy / 160 + xx / 400)
    fundo[..., 2] = 0.16
    base = Image.fromarray((fundo * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(8))
    try:
        fonte = ImageFont.truetype(str(RAIZ / "SinucaAAA/Assets/Sinuca/Fontes/Manrope-Bold.ttf"), 26)
        peq = ImageFont.truetype(str(RAIZ / "SinucaAAA/Assets/Sinuca/Fontes/Manrope-Bold.ttf"), 18)
        grande = ImageFont.truetype(str(RAIZ / "SinucaAAA/Assets/Sinuca/Fontes/Cormorant-SemiBold.ttf"), 46)
        serif = ImageFont.truetype(str(RAIZ / "SinucaAAA/Assets/Sinuca/Fontes/Cormorant-SemiBold.ttf"), 32)
    except OSError:
        fonte = peq = grande = serif = ImageFont.load_default()
    fontes = (fonte, peq, grande)
    Y1, Y2 = 10, 200
    X0 = placar(base, Y1, "bola8", fontes)
    placar(base, Y2, "sinuca", fontes)
    painel(base, (30, 380, W - 30, 620), 30)
    arr = np.asarray(base, dtype=np.float64) / 255
    TB = int(round(34 / 0.84))     # bolinha de 34 px (o quadrado inclui a sombra)

    def lados(oy, esquerda, direita, sinuca=False):
        cy = oy + 6 + 49
        for k, (n, ap, an) in enumerate(esquerda):
            cor = (CORES_SINUCA if sinuca else CORES_BOLA8)[n if n <= 8 else n - 8]
            centro(arr, bola(TB, cor, n, listrada=n > 8 and not sinuca, apagada=ap, anel=an), X0 + 6 + 300 + k * 36, cy)
        for k, (n, ap, an) in enumerate(direita):
            cor = (CORES_SINUCA if sinuca else CORES_BOLA8)[n if n <= 8 else n - 8]
            centro(arr, bola(TB, cor, n, listrada=n > 8 and not sinuca, apagada=ap, anel=an), X0 + 1234 - 300 - k * 36, cy)
        centro(arr, relogio(80, 0.62, (0.96, 0.84, 0.48)), X0 + 6 + 44, cy)

    # ---- bola 8: lisas × listradas, três lisas já caíram, a 4 acabou de cair (aro), trilho com a ordem das quedas
    lados(Y1, [(n, 1.0 if n in (2, 5, 6) else 0.0, 0.8 if n == 4 else 0) for n in range(1, 8)],
              [(n, 1.0 if n == 10 else 0.0, 0) for n in range(9, 16)])
    centro(arr, bola(int(44 / .84), CORES_BOLA8[8], 8, anel=0.9), X0 + 620, Y1 + 6 + 49 - 12)
    for k, n in enumerate([2, 10, 5, 6, 4]):
        cor = CORES_BOLA8[n if n <= 8 else n - 8]
        centro(arr, bola(TB, cor, n, listrada=n > 8), X0 + 620 - 320 + 26 + k * 38 + 13, Y1 + 133)
    # ---- sinuca: pontos + últimas convertidas (encostadas no meio), bola da vez no centro
    lados(Y2, [(n, 0, 0) for n in [6, 5, 1][::-1]], [(n, 0, 0) for n in [7, 2]], sinuca=True)
    centro(arr, bola(int(44 / .84), CORES_SINUCA[3], 3, anel=0.9), X0 + 620, Y2 + 6 + 49 - 12)

    # ---- estados soltos
    for k, n in enumerate(range(1, 8)):
        centro(arr, bola(84, CORES_SINUCA[n], n), 100 + k * 92, 450)
    for k, g in enumerate([0, 0.9, 1.8, 2.7, 6.2832]):
        centro(arr, bola(84, CORES_BOLA8[3], 11, listrada=True, giro=(g, 0.32)), 780 + k * 92, 450)
    for k, p in enumerate([1.0, 0.75, 0.5, 0.25, 0.08]):
        cor = (0.96, 0.84, 0.48) if p > 0.22 else (1.0, 0.48, 0.48)
        centro(arr, relogio(84, p, cor, pulso=0.6 if p < 0.22 else 0), 100 + k * 92, 560)
    centro(arr, bola(84, CORES_BOLA8[3], 3, apagada=1.0), 780, 560)
    centro(arr, bola(84, (0.16, 0.15, 0.17), 0, apagada=1.0), 872, 560)
    centro(arr, bola(84, CORES_BOLA8[8], 8, anel=1.0), 964, 560)

    img = Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ouro, claro = (245, 215, 122), (250, 247, 238)
    for oy, (n0, i0), (n1, i1) in [(Y1, ("Ana", "1220 · lisas · 4"), ("Beto", "1188 · listradas · 6")),
                                   (Y2, ("Ana", "rating 1220"), ("Beto", "rating 1188"))]:
        cy = oy + 55
        d.text((X0 + 6 + 94, cy - 32), n0, fill=claro, font=fonte)
        d.text((X0 + 6 + 94 + fonte.getlength(n0) + 6, cy - 24), "· você", fill=ouro, font=peq)
        d.text((X0 + 6 + 94, cy + 4), i0, fill=ouro, font=peq)
        d.text((X0 + 1234 - 94 - fonte.getlength(n1), cy - 32), n1, fill=claro, font=fonte)
        d.text((X0 + 1234 - 94 - peq.getlength(i1), cy + 4), i1, fill=ouro, font=peq)
        d.ellipse((X0 + 6 + 44 - 31, cy - 31, X0 + 6 + 44 + 31, cy + 31), fill=(23, 20, 18))
        d.text((X0 + 6 + 44 - 8, cy - 20), "A", fill=ouro, font=serif)
        d.ellipse((X0 + 1234 - 44 - 31, cy - 31, X0 + 1234 - 44 + 31, cy + 31), fill=(23, 20, 18))
        d.text((X0 + 1234 - 44 - 8, cy - 20), "B", fill=ouro, font=serif)
    d.text((X0 + 620 - peq.getlength("NA 8") / 2, Y1 + 72), "NA 8", fill=ouro, font=peq)
    d.text((X0 + 620 - peq.getlength("DA VEZ") / 2, Y2 + 72), "DA VEZ", fill=ouro, font=peq)
    d.text((X0 + 546 - 52 - 60, Y2 + 30), "12", fill=(255, 244, 204), font=grande)
    d.text((X0 + 1240 - 546 + 52, Y2 + 30), "9", fill=(255, 244, 204), font=grande)
    d.text((X0 + 620 - peq.getlength("trilho: na ordem em que caíram") / 2, Y1 + 160), "trilho: na ordem em que caíram", fill=ouro, font=peq)
    d.text((48, 388), "sinuca brasileira 1–7", fill=ouro, font=peq)
    d.text((736, 388), "rolando e assentando com o número", fill=ouro, font=peq)
    d.text((48, 604), "relógio da vez: de 45 s a 0", fill=ouro, font=peq)
    d.text((736, 604), "já caiu · grupo aberto · aro", fill=ouro, font=peq)
    img.save(saida)
    print("salvo:", saida)


if __name__ == "__main__":
    main()
