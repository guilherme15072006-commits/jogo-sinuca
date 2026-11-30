"""
Arte 2D "clube clássico flat" desenhada a partir das MESMAS medidas da física (EspecMesa):
mesa de pool (bola 8) e de sinuca, taco e o atlas com os números das bolas.

    python ferramentas/arte_flat.py            # gera tudo em arte2d/

Enquadramento igual ao do jogo: imagem 4096 × 2304 cobrindo 3,2 m × 1,8 m, origem no centro do campo.
Na imagem, o comprimento da mesa (Y do campo) fica na horizontal e o X do campo aponta para baixo.
"""
import math
import os
import random

from PIL import Image, ImageDraw, ImageFilter, ImageFont

AQUI = os.path.dirname(os.path.abspath(__file__))
SAIDA = os.path.join(AQUI, '..', 'arte2d')
FONTE = os.path.join(AQUI, '..', 'SinucaAAA', 'Assets', 'Sinuca', 'Fontes', 'Manrope-Bold.ttf')

W, H = 4096, 2304
ESCALA_M = 3.2              # metros na largura da imagem
SS = 2                      # super-amostragem
PPM = W * SS / ESCALA_M

# paleta da direção B (cores sólidas, sem contorno)
MADEIRA = (99, 56, 6)
MADEIRA_VEIO = (88, 49, 6)
MADEIRA_BORDA = (122, 70, 14)
PANO = (15, 110, 86)
PANO_CLARO = (21, 124, 98)
PANO_ESCURO = (12, 96, 75)
BORRACHA = (11, 92, 72)
BORRACHA_NARIZ = (24, 132, 104)
FURO = (4, 32, 26)
FUNDO_FURO = (2, 18, 15)
FORRO = (40, 40, 38)
LATAO = (239, 159, 39)
CREME = (250, 238, 218)


def mesa_pool():
    return dict(L=2.54, W=1.27, R=0.028575, boca_canto=0.117, boca_meio=0.130, kc=0.45, km=0.08, jd=0.05,
                furo=2.15, marcas='pool')


def mesa_sinuca():
    return dict(L=2.54, W=1.27, R=0.027, boca_canto=0.110, boca_meio=0.118, kc=0.45, km=0.08, jd=0.055,
                furo=2.15, marcas='sinuca')


def px(x, y):
    """Ponto do campo (x largura, y comprimento, metros) → pixel da imagem super-amostrada."""
    return (W * SS / 2 + y * PPM, H * SS / 2 + x * PPM)


def norm(v):
    l = math.hypot(*v)
    return (v[0] / l, v[1] / l)


def cruza(p, d, q, e):
    det = d[0] * (-e[1]) - d[1] * (-e[0])
    if abs(det) < 1e-12:
        return p
    r = (q[0] - p[0], q[1] - p[1])
    s = (r[0] * (-e[1]) - r[1] * (-e[0])) / det
    return (p[0] + d[0] * s, p[1] + d[1] * s)


def geometria(m):
    """Mesma conta da EspecMesa.Construir: tabelas com bicos e furos das caçapas."""
    w, l = m['W'] / 2, m['L'] / 2
    c = m['boca_canto'] / math.sqrt(2)
    mm = m['boca_meio'] / 2
    kc, km = m['kc'], m['km']
    tab = []
    for sx in (1, -1):
        tab.append(((sx * w, -l + c), (sx * w, -mm), norm((sx, -kc)), norm((sx, km)), (sx, 0)))
        tab.append(((sx * w, mm), (sx * w, l - c), norm((sx, -km)), norm((sx, kc)), (sx, 0)))
    for sy in (1, -1):
        tab.append(((-w + c, sy * l), (w - c, sy * l), norm((-kc, sy)), norm((kc, sy)), (0, sy)))
    rf = m['R'] * m['furo']
    furos = []
    for sy in (-1, 1):
        for sx in (-1, 1):
            d = norm((sx, sy))
            furos.append(((sx * w + d[0] * (rf - m['boca_canto'] / 2), sy * l + d[1] * (rf - m['boca_canto'] / 2)), rf, 'canto'))
    for sx in (-1, 1):
        furos.append(((sx * (w + rf * 0.5), 0.0), rf, 'meio'))
    return tab, furos


def desenhar_mesa(m, arquivo, semente=4):
    rng = random.Random(semente)
    img = Image.new('RGBA', (W * SS, H * SS), (0, 0, 0, 0))
    dr = ImageDraw.Draw(img)
    wb, wm = 0.05, 0.125
    w, l = m['W'] / 2, m['L'] / 2
    ext_x, ext_y = w + wb + wm, l + wb + wm
    tab, furos = geometria(m)

    # sombra da mesa no chão (suave, deslocada para baixo)
    sombra = Image.new('RGBA', img.size, (0, 0, 0, 0))
    ds = ImageDraw.Draw(sombra)
    a, b = px(-ext_x + 0.02, -ext_y), px(ext_x + 0.05, ext_y)
    ds.rounded_rectangle([a, b], radius=0.06 * PPM, fill=(0, 0, 0, 120))
    sombra = sombra.filter(ImageFilter.GaussianBlur(0.03 * PPM))
    img.alpha_composite(sombra)

    # madeira com veio (linhas finas e irregulares ao longo do comprimento)
    a, b = px(-ext_x, -ext_y), px(ext_x, ext_y)
    dr.rounded_rectangle([a, b], radius=0.05 * PPM, fill=MADEIRA)
    for k in range(260):
        xx = -ext_x + rng.random() * 2 * ext_x
        y0 = -ext_y + rng.random() * 2 * ext_y
        comp = 0.2 + rng.random() * 0.9
        pts = [px(xx + 0.004 * math.sin(t * 7 + k), y0 + t * comp) for t in [i / 12 for i in range(13)]]
        pts = [p for p in pts if abs((p[1] - H * SS / 2) / PPM) < ext_x - 0.01 and abs((p[0] - W * SS / 2) / PPM) < ext_y - 0.01]
        if len(pts) > 1:
            dr.line(pts, fill=MADEIRA_VEIO, width=max(1, int(0.0025 * PPM)))
    # filete claro na borda de dentro da madeira (onde encontra a borracha)
    a, b = px(-(w + wb + 0.006), -(l + wb + 0.006)), px(w + wb + 0.006, l + wb + 0.006)
    dr.rounded_rectangle([a, b], radius=0.012 * PPM, fill=MADEIRA_BORDA)

    # pano (degradê radial bem leve: centro um pouco mais claro, como sob a luminária)
    pano = Image.new('RGBA', img.size, (0, 0, 0, 0))
    dp = ImageDraw.Draw(pano)
    a, b = px(-(w + wb), -(l + wb)), px(w + wb, l + wb)
    dp.rectangle([a, b], fill=PANO_ESCURO)
    for i in range(30, 0, -1):
        f = i / 30
        cor = tuple(int(PANO_ESCURO[j] + (PANO_CLARO[j] - PANO_ESCURO[j]) * (1 - f)) for j in range(3))
        ea, eb = px(-w * f * 1.1, -l * f * 1.05), px(w * f * 1.1, l * f * 1.05)
        dp.ellipse([ea, eb], fill=cor)
    mascara = Image.new('L', img.size, 0)
    ImageDraw.Draw(mascara).rectangle([a, b], fill=255)
    pano.putalpha(mascara)
    img.alpha_composite(pano)
    dr = ImageDraw.Draw(img)

    # borrachas (forradas de pano): polígono com as pontas cortadas nos bicos
    for A, B, jA, jB, n in tab:
        t = norm((B[0] - A[0], B[1] - A[1]))
        def ponto(o, ponta, jaw):
            base = (A[0] + n[0] * o, A[1] + n[1] * o)
            return cruza(base, t, ponta, jaw)
        nA, nB = ponto(0, A, jA), ponto(0, B, jB)
        fA, fB = ponto(wb, A, jA), ponto(wb, B, jB)
        dr.polygon([px(*nA), px(*nB), px(*fB), px(*fA)], fill=BORRACHA)
        # sombra fina no pano junto ao nariz
        off = 0.006
        sA, sB = (nA[0] - n[0] * off, nA[1] - n[1] * off), (nB[0] - n[0] * off, nB[1] - n[1] * off)
        dr.polygon([px(*nA), px(*nB), px(*sB), px(*sA)], fill=(10, 84, 66))
        # nariz iluminado
        hA, hB = ponto(0.009, A, jA), ponto(0.009, B, jB)
        dr.line([px(*hA), px(*hB)], fill=BORRACHA_NARIZ, width=int(0.006 * PPM))

    # caçapas: forro escuro na madeira, furo e fundo
    for (c, r, tipo) in furos:
        cx, cy = px(*c)
        rr = (r + 0.016) * PPM
        dr.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=FORRO)
        rr = (r + 0.004) * PPM
        dr.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=FURO)
        rr = r * 0.72 * PPM
        dr.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=FUNDO_FURO)
    # o furo come o canto das borrachas e do pano: redesenha o pano por baixo? (o furo vem por cima, como na mesa real)

    # marcas na madeira (losangos creme)
    meio = w + wb + wm * 0.5
    pts = [(sx * meio, l * k / 4) for sx in (1, -1) for k in (-3, -2, -1, 1, 2, 3)]
    pts += [(w * k / 2, sy * (l + wb + wm * 0.5)) for sy in (1, -1) for k in (-1, 0, 1)]
    for x, y in pts:
        cx, cy = px(x, y)
        s = 0.0085 * PPM
        dr.polygon([(cx, cy - s), (cx + s * 0.7, cy), (cx, cy + s), (cx - s * 0.7, cy)], fill=CREME)

    # linhas do pano
    linha = (210, 235, 225, 70)
    camada = Image.new('RGBA', img.size, (0, 0, 0, 0))
    dl = ImageDraw.Draw(camada)
    lw = max(2, int(0.0022 * PPM))
    if m['marcas'] == 'pool':
        y = -m['L'] / 4
        dl.line([px(-w, y), px(w, y)], fill=linha, width=lw)
        for (x, yy) in ((0, m['L'] / 4), (0, -m['L'] / 4)):
            cx, cy = px(x, yy)
            s = 0.005 * PPM
            dl.ellipse([cx - s, cy - s, cx + s, cy + s], fill=(230, 245, 238, 150))
    else:
        yl = -l + 0.2065 * m['L']
        rd = 0.1642 * m['W']
        dl.line([px(-w, yl), px(w, yl)], fill=linha, width=lw)
        arco = [px(math.cos(math.pi + math.pi * i / 64) * rd, yl + math.sin(math.pi + math.pi * i / 64) * rd) for i in range(65)]
        dl.line(arco, fill=linha, width=lw)
        for (x, yy) in ((w / 2, m['L'] / 4), (rd, yl), (-rd, yl), (0, yl), (0, 0), (0, m['L'] / 4), (0, l - 0.0908 * m['L'])):
            cx, cy = px(x, yy)
            s = 0.0045 * PPM
            dl.ellipse([cx - s, cy - s, cx + s, cy + s], fill=(230, 245, 238, 150))
    img.alpha_composite(camada)

    final = img.resize((W, H), Image.LANCZOS)
    final.save(os.path.join(SAIDA, arquivo))
    print('mesa →', arquivo)


def desenhar_taco(arquivo):
    """Taco deitado, ponteira à direita: 4096 × 128, 1,45 m em 4096/1,01 px."""
    L = 1.45
    ppm = 4096 / (L * 1.01) * SS
    img = Image.new('RGBA', (4096 * SS, 128 * SS), (0, 0, 0, 0))
    dr = ImageDraw.Draw(img)
    x0 = (4096 * SS - L * ppm) / 2
    cy = 64 * SS

    def raio(t):  # t de 0 (pé) a 1 (ponteira)
        return (0.0148 - 0.0085 * max(0, (t - 0.38) / 0.62) ** 0.85) if t > 0.38 else 0.0148 - 0.0012 * t

    def trecho(t0, t1, cor, claro=None):
        pts_up = [(x0 + (t0 + (t1 - t0) * i / 20) * L * ppm, cy - raio(t0 + (t1 - t0) * i / 20) * ppm) for i in range(21)]
        pts_dn = [(x, 2 * cy - y) for x, y in reversed(pts_up)]
        dr.polygon(pts_up + pts_dn, fill=cor)
        if claro:
            faixa = [(x, y + (cy - y) * 0.45) for x, y in pts_up]
            faixa2 = [(x, y + (cy - y) * 0.2) for x, y in reversed(pts_up)]
            dr.polygon(faixa + faixa2, fill=claro)

    trecho(0.0, 0.012, (28, 28, 28))
    trecho(0.012, 0.30, (59, 36, 18), (74, 46, 24))
    # pontas decorativas no cabo (losangos dourados)
    for i in range(4):
        t = 0.06 + i * 0.06
        x = x0 + t * L * ppm
        s = raio(t) * ppm * 0.55
        dr.polygon([(x - s * 2, cy), (x, cy - s), (x + s * 2, cy), (x, cy + s)], fill=LATAO)
    trecho(0.30, 0.38, (107, 62, 28), (128, 76, 36))
    trecho(0.38, 0.39, LATAO)
    trecho(0.39, 0.985, (243, 227, 195), (252, 243, 224))
    trecho(0.985, 0.994, (250, 250, 246))
    trecho(0.994, 1.0, (47, 111, 176))
    img.resize((4096, 128), Image.LANCZOS).save(os.path.join(SAIDA, arquivo))
    print('taco →', arquivo)


def desenhar_numeros(arquivo):
    """Atlas 4 × 4 de 256 px: célula k = número k (0 vazio). Texto escuro centralizado, em fundo transparente."""
    n = 256
    img = Image.new('RGBA', (4 * n, 4 * n), (0, 0, 0, 0))
    dr = ImageDraw.Draw(img)
    f = ImageFont.truetype(FONTE, 150)
    for k in range(1, 16):
        cx, cy = (k % 4) * n + n / 2, (k // 4) * n + n / 2
        t = str(k)
        bb = dr.textbbox((0, 0), t, font=f)
        dr.text((cx - (bb[2] - bb[0]) / 2 - bb[0], cy - (bb[3] - bb[1]) / 2 - bb[1]), t, font=f, fill=(24, 24, 24, 255))
        if k in (6, 9):  # sublinhado para não confundir 6 com 9
            dr.rectangle([cx - 30, cy + 66, cx + 30, cy + 74], fill=(24, 24, 24, 255))
    img.save(os.path.join(SAIDA, arquivo))
    print('números →', arquivo)


if __name__ == '__main__':
    os.makedirs(SAIDA, exist_ok=True)
    desenhar_mesa(mesa_pool(), 'mesa_pool.png')
    desenhar_mesa(mesa_sinuca(), 'mesa_sinuca_flat.png')
    desenhar_taco('taco_flat.png')
    desenhar_numeros('numeros.png')
