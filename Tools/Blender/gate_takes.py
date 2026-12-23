# 문으로 들어오는 컷신의 걸음 · 돌아보기 · 총 들기 표 (build_gate_walk.py가 읽음). 시각은 초, 거리는 모델 단위. 수치는 모두 임시 값.
STYLE = dict(
    sway=1.0, stand_sway=1.9,           # 골반이 디딘 발 쪽으로 나가는 정도: 걸을 때, 설 때
    hip_yaw=7.5, hip_roll=5.5, stand_roll=5.5, tilt=3.0,
    chest_yaw=0.62, chest_roll=0.32, lean=0.5, chin=2.0,
    bend=0.35, bounce=0.92, drop=-0.003,   # 무릎을 덜 펴는 정도, 위아래로 들썩이는 비율, 낮춘 높이
    armL=13.0, armR=7.0, elbowL=15.0, elbowR=7.0, restL=2.0, restR=3.0, wideL=5.0, wideR=1.0, shoulder=0.0,
    knee_in=3.0)

class Take:
    def __init__(self, name, length, steps, rests=(), jolts=(), glance=None, **style):
        self.name, self.length, self.steps, self.rests, self.jolts, self.glance = name, length, steps, rests, jolts, glance
        self.style = dict(STYLE, **style)

WIDTH = 0.026                           # 걸음의 폭 절반: 거의 한 줄로 걸음
def walk(first, t0, beat, stride, count, s0=0.0, side="R"):
    """고른 걸음 count개. 처음은 t0에 s0을 디딤"""
    out = []
    for k in range(count):
        sd = side if k % 2 == 0 else ("L" if side == "R" else "R"); st = Step(sd, t0 + k * beat, s0 + k * stride, WIDTH * SIDES[sd])
        st.double = 0.21 * beat; out.append(st)
    return out
def add(steps, dt, ds, x=None, **kw):
    """바로 앞 걸음에서 dt초 뒤, ds만큼 앞에 다른 발을 디딤"""
    p = steps[-1]; sd = "L" if p.side == "R" else "R"; st = Step(sd, p.t + dt, p.s + ds, (WIDTH if x is None else x) * SIDES[sd], **kw)
    st.double = 0.24 * dt; steps.append(st); return st

def look_back(at, way, turn=0.46, hold=0.45, back=0.62, head=70.0, chest=20.0, hips=5.0, eye=26.0, nod=5.0, tilt=4.0):
    """어깨 너머로 한 번 돌아봄. 눈 → 고개 → 가슴 → 골반 순서로 가고, 돌아올 때도 눈이 먼저. way = +1 왼쪽"""
    def run(T):
        def part(delay, slow, amount, k=0.40, lead=0.0):
            a = np.array([skew((t - at - delay) / (turn * slow), k) for t in T]); r = at + turn + hold - lead
            b = np.array([skew((t - r - delay * 0.7) / (back * slow), k + 0.03) for t in T]); return way * amount * (a - b)
        h = part(0.07, 1.0, head); e = part(0.0, 0.42, 1.0, 0.35, 0.05)
        # 눈: 먼저 끝까지 갔다가 고개가 따라오는 만큼 풀리고, 보고 있을 때는 조금 더 뒤를 봄
        want = part(0.0, 0.40, head + chest * 0 + eye, 0.35, 0.05); eyes = np.clip(want - h, -30, 30)
        mid = np.array([math.sin(math.pi * min(1, max(0, (t - at - 0.05) / (turn * 1.05)))) ** 2 for t in T]); r0 = at + turn + hold
        mid2 = np.array([math.sin(math.pi * min(1, max(0, (t - r0 - 0.03) / (back * 1.0)))) ** 2 for t in T])
        def shut(t0, d=0.15): return np.array([smooth((t - t0) / 0.055) * (1 - smooth((t - t0 - d * 0.5) / 0.085)) for t in T])
        still = np.array([smooth((t - at) / turn) * (1 - smooth((t - r0) / back)) for t in T])
        return dict(eye=eyes, head=h, chest=part(0.13, 1.15, chest, 0.44), hips=part(0.19, 1.2, hips, 0.46), nod=nod * mid + nod * 0.5 * mid2 - 1.5 * still, tilt=way * tilt * still * -1.0,
                    blink=np.clip(shut(at + 0.06) + 0.9 * shut(r0 + 0.05), 0, 1), gaze_up=-3.0 * still)
    return run

# 고른 걸음 → 뒤에서 쾅 → 내딛던 발로 멈춰 서고, 고개만 돌려 한 번 봄 → 앞을 보며 왼발을 벌려 디디고 총을 들어 총 컷신의 첫 자세로
SLAM = 3.00          # 문이 꽂히는 때
CUT = 3.72           # 돌아보는 화면으로 바뀌는 때. 여기부터는 총 컷신의 모델이 이 동작을 이어받음
JOIN = 6.10          # 총 컷신의 첫 프레임과 똑같은 자세가 되는 때
WARM = 0.70          # 이어받는 모델을 이만큼 먼저 움직여 둠 (옷이 이미 흔들리고 있게)
# 총 컷신 첫 자세로 넘어가는 때: 부위마다 (시작, 걸리는 시간, 가장 빠른 때 0~1, 따라오는 용수철 Hz, 감쇠). 골반 → 가슴 → 위팔 → 아래팔 → 손 순서
RAISE = dict(
    hips=(5.12, 0.90, 0.46, 0, 0), chest=(5.16, 0.90, 0.45, 0, 0), head=(5.36, 0.70, 0.48, 0, 0), legs=(5.45, 0.60, 0.50, 0, 0),
    upper=(5.00, 0.72, 0.43, 2.9, 0.62), fore=(5.03, 0.72, 0.41, 3.0, 0.56), hand=(5.15, 0.70, 0.45, 3.4, 0.50), finger=(5.45, 0.50, 0.50, 0, 0),
    free=(5.15, 0.92, 0.46, 2.0, 0.60))
DIP = (4.94, 0.22, 0.05)      # 들기 직전에 팔을 살짝 내려 힘을 모음: 시작, 걸리는 시간, 정도

def entrance(left_foot):
    """left_foot = (s, x, yaw): 총 컷신 첫 자세의 왼발 자리"""
    beat, stride = 0.55, 0.40
    st = walk("R", -2.45, beat, stride, 10)                 # 마지막 고른 걸음은 -2.45 + 9 x 0.55 = 2.50
    a = add(st, 0.58, 0.29, x=0.034, heel=11.0, push=42.0, yaw=9.0)                      # 쾅 하는 순간 내딛던 발 (3.08)
    e = add(st, 0.62, -0.035, x=0.050, yaw=13.0, toe=15.0); e.double = 0.17              # 힘을 뺀 발은 뒤꿈치를 든 채 옆에 모음
    s, x, yaw = left_foot(a); e.off = 5.00
    n = Step("L", 5.44, s, x, yaw=yaw, heel=5.0); n.double = 0.16; st.append(n)          # 그 발을 옆으로 벌려 디디며 몸을 앞으로 되돌림
    return Take("", JOIN, st, rests=((3.12, 0.52, "R", 0.82), (5.22, 0.62, "L", 0.60)), jolts=((SLAM, 0.34),), glance=look_back(3.98, 1, turn=0.50, hold=0.42, back=0.66))
