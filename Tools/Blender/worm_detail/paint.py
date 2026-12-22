# 텍스처 칠하기 (worm.py가 이어서 실행, 부위마다 스레드 하나). 값은 재질 색에 곱하는 색이라 1 = 재질 색 그대로
def relief(D, px):               # 굴곡에서 골(line) · 등성이(high)
    fine = D - gauss(D, 5 * px, 5 * px); wide = D - gauss(D, 26 * px, 26 * px)
    return fine, wide, sstep(.004, .02, -fine), sstep(.008, .05, -wide), sstep(.002, .03, wide)

def flesh(U, W, D, Y, seed, px, belly, back, ink=.85):
    """살결: 골은 짙은 포도주색, 등성이는 밝게, 배는 살구색, 등은 어둡게, 핏줄 · 땀구멍 · 잔주름"""
    H, Wd = D.shape; fine, wide, line, low, high = relief(D, px); T = np.ones((H, Wd, 3), np.float32); n1 = Noise(seed, 1, 6, 5)(U, Y); n2 = Noise(seed + 1, 5, 20, 16)(U, Y)
    T = tint(T, (1.22, 1.42, 1.28), belly); T = tint(T, (.80, .68, .84), back)
    T *= (1 + .10 * n1 + .05 * n2)[..., None]; T = tint(T, (.90, .72, 1.02), sstep(.25, .9, Noise(seed + 2, 2, 7, 4)(U, Y)) * .7)
    T = tint(T, (1.20, 1.26, 1.18), high * .85); T = tint(T, (.62, .48, .62), low * .8); T = tint(T, (.42, .32, .40), line * ink)
    s = Wd / 2048
    vein = gauss(branches(H, Wd, seed + 3, int(9 * H / 512), (160 * s, 330 * s), (3.2 * s, 4.6 * s)), .8, .8); T = tint(T, (.74, .56, .86), np.clip(vein, 0, 1) * .62 * (1 - .6 * line))
    wr = strokes(H, Wd, seed + 4, int(330 * H / 512), (40 * s, 150 * s), (1.1 * s, 2.1 * s), (-.28, .28)); T = tint(T, (.74, .64, .74), gauss(wr, .6, .6) * .55)
    hi = strokes(H, Wd, seed + 5, int(150 * H / 512), (30 * s, 110 * s), (1.0 * s, 1.9 * s), (-.25, .25)); T = tint(T, (1.16, 1.2, 1.16), gauss(hi, .6, .6) * .6)
    r = np.random.default_rng(seed + 6); k = int(420 * H / 512); po = splat(H, Wd, r.uniform(0, Wd, k), r.uniform(0, H, k), r.uniform(1.2, 3.4, k) * s); T = tint(T, (.66, .52, .62), po * .6)
    return T

TEX = {}; QT = float(os.environ.get('WORM_TEX', '1'))   # 작업 중에는 0.5로 줄여 빨리 봄
def grid(H, W): return np.meshgrid((np.arange(W) + .5) / W, (np.arange(H) + .5) / H)
def paint_body(i):
    H, Wd = int(512 * QT), int(2048 * QT); b = BODY[i]
    U, W = grid(H, Wd); D = b(U, W); Y = BP.y(W); up = np.sin(TAU * U)
    edge = Noise(40 + i, 2, 6, 2)(U, Y) * .10
    T = flesh(U, W, D, Y, 1000 + 50 * i, 1.6, sstep(.45, .75, -up + edge), sstep(.25, .95, up + edge))
    T = tint(T, (1.18, 1.16, 1.12), np.exp(-((Y - 2.62) / .07) ** 2) * (W < LIP) * .8)               # 테 끝은 닳아서 밝음
    T = tint(T, (.30, .20, .30), (1 - sstep(1.0, 1.34, Y)) * (W < LIP) * .9); T = tint(T, (.34, .24, .34), sstep(LIP, LIP + .05, W) * .9)   # 앞 마디 테에 가려지는 곳 · 테 안쪽
    for a in horn_angles(i):     # 뿔 둘레는 붉게 부어오름
        d = np.hypot(((U - a + .5) % 1 - .5) * TAU * 1.18, Y - 1.77); T = tint(T, (.62, .42, .50), np.exp(-((d - .52) / .16) ** 2) * .6 * (W < LIP))
    return T
def paint_head():
    # 머리
    U, W = grid(int(1024 * QT), int(2048 * QT)); D = hd(U, W); Y = HP.y(W); o = W < RIM; up = np.sin(TAU * U)
    T = flesh(U, W, D, Y, 2000, 1.8, sstep(.5, .85, -up) * o * .8, sstep(.3, .95, up) * o, .6)
    T = tint(T, (1.38, 1.25, 1.25), np.exp(-((W - RIM) / .06) ** 2) * .75)                                # 입술
    T = tint(T, (1.25, .72, .78), (~o) * sstep(RIM, RIM + .1, W) * .75); T = tint(T, (.34, .22, .30), (~o) * sstep(-.55, .1, Y) * .85)          # 목구멍은 안쪽으로 갈수록 어두움
    T = tint(T, (.35, .24, .34), o * sstep(.82, 1.0, Y) * .9)
    return T
def paint_tail():
    # 꼬리
    U, W = grid(int(512 * QT), int(2048 * QT)); D = tl(U, W); Y = TP.y(W); up = np.sin(TAU * U); o = W < TL
    T = flesh(U, W, D, Y, 3000, 1.6, sstep(.45, .8, -up) * o * .8, sstep(.3, .95, up) * o)
    T = tint(T, (1.2, 1.16, 1.14), np.exp(-((W - TL) / .05) ** 2) * .7); T = tint(T, (.36, .24, .34), (~o) * sstep(TL, TL + .25, W) * .85); T = tint(T, (.32, .22, .32), (1 - sstep(26.3, 26.62, Y)) * o * .9)
    return T
def paint_horn():
    # 뿔: 밑동은 갈색으로 물들고 끝은 희게, 나이테 · 세로 결 · 금
    Hh, Wh = 1024, 1024; U, W = grid(Hh, Wh); T = np.ones((Hh, Wh, 3), np.float32); n = Noise(4000, 4, 24, 5)(U, W * 3); t = W + .05 * n
    T = tint(T, (.36, .22, .20), 1 - sstep(.02, .30, t)); T = tint(T, (.72, .56, .44), (1 - sstep(.22, .62, t)) * .9); T = tint(T, (1.12, 1.12, 1.10), sstep(.6, .95, t))
    rg = np.mod(W * 8 + .12 * n, 1); T = tint(T, (.58, .44, .36), np.clip(1 - rg / .10, 0, 1) * (1 - sstep(.55, .9, W)) * .7); T = tint(T, (1.10, 1.08, 1.04), sstep(.7, 1, rg) * (1 - W) * .5)
    T = tint(T, (.76, .64, .54), gauss(strokes(Hh, Wh, 4001, 240, (60, 260), (1.2, 2.6), (1.35, 1.8), .08), .7, .7) * .55); T = tint(T, (.45, .32, .28), gauss(strokes(Hh, Wh, 4002, 16, (120, 300), (1.8, 3.2), (1.3, 1.85), .22), .6, .6) * .8)
    T *= (1 + .06 * n)[..., None]; return T
def paint_eye():
    # 눈: 앞에서 본 그림
    N = 1024; yy, xx = np.mgrid[0:N, 0:N]; X = ((xx + .5) / N - .5) * 1.9; Z = ((yy + .5) / N - .5) * 1.9; R = np.hypot(X, Z); A = np.arctan2(Z, X) / TAU % 1; P0 = pupil(A)
    f = Noise(5000, 18, 60, 6, 26, .3)(A, R); g = Noise(5001, 5, 16, 8, 16)(A, R); T = np.ones((N, N, 3), np.float32); IR = .64 + .012 * g
    k = np.clip((R - P0) / (IR - P0), 0, 1); iris = np.stack([mix(1.22, .80, k), mix(1.10, .34, k), mix(.62, .10, k)], -1) * (1 + .34 * f * sstep(0, .25, k))[..., None]; m = 1 - sstep(-.006, .006, R - IR)
    scl = np.stack([1.02 - .1 * R, .98 - .28 * R, .92 - .3 * R], -1) * (1 + .06 * g)[..., None]; r = np.random.default_rng(5002); v = np.zeros((N, N), np.float32)
    xs = []; ys = []; rs = []
    def crawl(a, rad, w, dep):
        while rad > .69 + .05 * r.random():
            xs.append((math.cos(a) * rad / 1.9 + .5) * N); ys.append((math.sin(a) * rad / 1.9 + .5) * N); rs.append(max(.9, w)); rad -= .0035; a += r.normal(0, .012); w *= .985
            if dep and r.random() < .03: crawl(a + r.choice([-1, 1]) * .035, rad, w * .7, dep - 1)
    for i in range(34): crawl(i / 34 * TAU + r.uniform(-.06, .06), .95, r.uniform(4.5, 8), 2)
    scl = tint(scl, (.95, .22, .12), gauss(splat(N, N, xs, ys, rs), .7, .7) * .85); T = mix(scl, iris, m[..., None])
    T = tint(T, (.42, .14, .10), np.exp(-((R - IR) / .028) ** 2) * .9); T = tint(T, (.35, .12, .08), np.exp(-((R - P0) / .022) ** 2) * .8); T = tint(T, (.55, .28, .25), sstep(.80, .93, R) * .8)
    return T

from concurrent.futures import ThreadPoolExecutor
with ThreadPoolExecutor(6) as ex:
    jobs = [ex.submit(paint_body, i) for i in range(VAR)]; rest = {n: ex.submit(g) for n, g in (('Head', paint_head), ('Tail', paint_tail), ('Horn', paint_horn), ('Eye', paint_eye))}
    TEX['Flesh'] = save_png(os.path.join(OUT, 'WormD_Flesh.png'), np.concatenate([j.result() for j in jobs]), even=True)
    for n, j in rest.items(): TEX[n] = save_png(os.path.join(OUT, f'WormD_{n}.png'), j.result(), even=n in ('Head', 'Tail'))
print('PAINT %.1fs' % (time.time() - T0))
