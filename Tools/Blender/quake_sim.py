# 흔들리는 땅 위의 몸을 계산함 (순수 파이썬). 좌표: x = 캐릭터 왼쪽 +, y = 뒤 +, z = 위 +. 단위는 모델 단위 · 초 · 라디안
# 땅에 붙은 자리에서 보면 땅이 튈 때마다 몸이 반대로 떠밀림. 발은 그대로 있고 골반 → 가슴 → 머리 순서로 더 멀리 쓸려감.
# 사람은 약 0.1초 늦게 버티므로 늘 한 박자 늦고, 무게중심이 발 밖으로 나가면 그쪽으로 발이 나감.
import math
W = math.sqrt(9.8 / 1.4754 / .60)      # 거꾸로 선 진자로 본 몸의 빠르기
# 충격 (임시 값). 1.9초까지는 BossEntrance.Jolts와 같은 표라 몸과 화면이 함께 덜컥거림. 고치면 둘 다 고칠 것
#   시각, 몸이 떠밀리는 속도 (왼쪽, 뒤, 위아래), 몸통이 비틀리는 속도
# 큰 충격 네 번(.34 · .86 · 1.36 · 1.80)과 그 사이의 쉼. 뒤에 붙은 작은 충격은 땅이 한 번에 멎지 않는 덜컥거림
JOLTS = [(.34, .16, .12, -.80, .8), (.44, -.16, .06, -.30, -.6), (.86, -.24, .40, -1.00, -1.3), (.97, .10, .06, .35, .5),
         (1.36, .20, .44, -1.10, 1.5), (1.48, -.12, .05, .30, -.5), (1.80, -.12, .92, 1.25, -1.2), (1.92, .10, .22, -1.30, .8), (2.34, .10, -.10, -.50, .5),
         (3.02, -.14, .12, -.70, -.8)]
HOME = [("L", 3.46, 3.74), ("R", 3.72, 4.02), ("L", 3.98, 4.20)]   # 화면 밖에 있는 동안 제자리로 걸어 돌아옴
def ease(k): k = max(0., min(1., k)); return k * k * (3 - 2 * k)
def simulate(length=4.7, hz=240):
    dt = 1 / hz; n = int(length * hz) + 1; lag = int(.11 * hz)
    foot = {"L": [0., 0.], "R": [0., 0.]}; swing = None; last = -1.; out = []; hist = []; steps = []
    px = py = vx = vy = 0.; z = -.012; vz = 0.; tp = tr = wp = wr = 0.; hp = hr = hwp = hwr = 0.; yw = yv = 0.
    arm = {s: [0.14, 0., 0., 0.] for s in "LR"}; alarm = 0.; home = list(HOME)
    for i in range(n):
        t = i * dt; ax = ay = az = ay_ = 0.; tw = 0.
        for a, jx, jy, jz, jt in JOLTS:       # 충격은 0.05초 안에 다 들어옴
            if a <= t < a + .05: w = (1 - math.cos(2 * math.pi * (t - a) / .05)) / .05; ax += jx * w; ay += jy * w; az += jz * w; tw += jt * w
        calm = ease((t - 3.35) / .5)
        # 받치는 자리: 발이 떠 있으면 디딘 발 쪽
        sup = [(foot["L"][k] + foot["R"][k]) / 2 for k in (0, 1)]
        if swing:
            s, t0, t1, a, b, h = swing; k = (t - t0) / (t1 - t0); o = "R" if s == "L" else "L"
            sup = [sup[j] * .45 + (foot[o][j] + (0 if j else (.05 if o == "L" else -.05))) * .55 for j in (0, 1)]
            if k >= 1: foot[s] = list(b); swing = None; last = t; vz -= .16
        hist.append((px, py, vx, vy, tp, tr, wp, wr, sup[0], sup[1])); d = hist[max(0, len(hist) - 1 - int(lag * (1 - calm)))]
        # 골반: 넘어지려는 힘 - 늦게 오는 버티는 힘 + 충격
        hold = 2.1 + 2.2 * calm; damp = 4.2 + 3 * calm
        vx += (W * W * (px - sup[0]) - W * W * hold * (d[0] - d[8]) - damp * d[2]) * dt + ax * dt
        vy += (W * W * (py - sup[1]) - W * W * hold * (d[1] - d[9]) - damp * d[3]) * dt + ay * dt
        px += vx * dt; py += vy * dt
        ex, ey = px + vx / W - sup[0], py + vy / W - sup[1]; out_ = math.hypot(ex, ey)
        dx, dy = d[0] + d[2] / W - d[8], d[1] + d[3] / W - d[9]
        # 놀란 정도: 빨리 오르고 천천히 가라앉음
        want = min(1., out_ / .30 + .25 * min(1, (abs(ax) + abs(ay) + abs(az)) / 20)) * (1 - calm); alarm += (want - alarm) * dt * (14 if want > alarm else 3.4)
        # 몸통: 충격이 온 쪽으로 먼저 쓸려가고, 늦게 반대로 숙여 버팀. 앞으로 숙임 +, 왼쪽 기울기 +
        gp, gr = .55 * dy + .03 * alarm, -.50 * dx
        k1, c1 = 70., 10.5
        wp += (-k1 * (d[4] * .5 + tp * .5 - gp) - c1 * wp) * dt - 5.6 * ay * dt - .22 * az * dt; tp += wp * dt
        wr += (-k1 * (d[5] * .5 + tr * .5 - gr) - c1 * wr) * dt + 3.6 * ax * dt; tr += wr * dt
        # 머리: 가슴보다 더 늦게 꺾였다가 보스 쪽을 보려고 되돌아옴 (가슴에 대한 각도)
        hwp += (-150 * (hp + .55 * tp) - 11 * hwp) * dt - 2.4 * ay * dt - .50 * az * dt; hp += hwp * dt
        hwr += (-150 * (hr + .60 * tr) - 11 * hwr) * dt + 1.2 * ax * dt; hr += hwr * dt
        yt = -1.1 * (foot["R"][1] - foot["L"][1]); yv += (-80 * (yw - yt) - 8 * yv) * dt + tw * .55 * dt; yw += yv * dt
        zt = -.012 - .034 * alarm - .06 * min(.5, math.hypot(foot["L"][0] - foot["R"][0], foot["L"][1] - foot["R"][1])); zt *= 1 - calm
        vz += (-230 * (z - zt) - 15 * vz) * dt + az * .75 * dt; z += vz * dt
        # 팔: 힘을 빼고 매달려 있다가 놀란 만큼 옆으로 들림. 넘어지는 쪽의 반대 팔이 더 높이
        for s, sg in (("L", 1), ("R", -1)):
            q = arm[s]; up = .14 + alarm * (.72 if s == "L" else .52) * (1 - 1.1 * max(-.5, min(.5, sg * dx / .2)) * .6)
            q[1] += (-105 * (q[0] - up) - 9.5 * q[1]) * dt + (-sg * 1.6 * ax + 1.3 * abs(az)) * dt * .8; q[0] += q[1] * dt
            fw = (.42 if s == "L" else -.12) * alarm + (.5 if s == "L" else .15) * max(0, dy)
            q[3] += (-70 * (q[2] - fw) - 6.5 * q[3]) * dt + (2.2 * ay + sg * .8 * tw * .3) * dt; q[2] += q[3] * dt   # 앞으로 +
        # 발: 무게중심이 발 밖으로 나가면 그쪽으로 내디딤
        if home and t >= home[0][1] and not swing:
            s, t0, t1 = home.pop(0); b = [0., 0.] if (s == "R" or not home) else [0., foot["L"][1] * .42]; swing = (s, t0, t1, list(foot[s]), b, .05); steps.append((s, t0, t1, b[0], b[1], .05, 0))
        elif not swing and t < 3.35 and t - last > (.05 if t > 1.8 else .16) and out_ > .12 and not any(-.055 < a - t < .12 for a, *_ in JOLTS[:7]):   # 곧 올 충격을 미리 알고 딛지 않고, 다 떠밀린 뒤에 그만큼 멀리 디딤
            back = abs(ey) > abs(ex) * .8
            s = max("LR", key=lambda f: (foot["R" if f == "L" else "L"][1] - foot[f][1]) * (1 if ey > 0 else -1)) if back and abs(foot["L"][1] - foot["R"][1]) > .03 else ("L" if ex > 0 else "R")
            o = "R" if s == "L" else "L"; g = .5 if out_ > .3 else .75
            b = [sup[0] + ex * 1.0, sup[1] + ey * (1.05 if t > 1.8 else 1.25) + .02]
            b[0] = max(b[0], foot[o][0] + .02, -.03) if s == "L" else min(b[0], foot[o][0] - .02, .03)
            b[0] = max(-.08, min(.08, b[0])); r = math.hypot(b[0] - foot[o][0], b[1] - foot[o][1])
            if r > .28: b = [foot[o][j] + (b[j] - foot[o][j]) * .28 / r for j in (0, 1)]
            m = math.hypot(b[0] - foot[s][0], b[1] - foot[s][1])
            if m > .035: swing = (s, t, t + (.13 if t > 1.8 else .17) + .22 * min(.5, m), list(foot[s]), b, .026 + .10 * min(.5, m)); steps.append((s, t, swing[2], b[0], b[1], swing[5], (9 if s == 'L' else -11)))
        if i % (hz // 60) == 0:
            f = {}
            for s in "LR":
                if swing and swing[0] == s:
                    k = ease((t - swing[1]) / (swing[2] - swing[1])); f[s] = [swing[3][0] + (swing[4][0] - swing[3][0]) * k, swing[3][1] + (swing[4][1] - swing[3][1]) * k, swing[5] * math.sin(math.pi * max(0, min(1, (t - swing[1]) / (swing[2] - swing[1])))) ** .8]
                else: f[s] = [foot[s][0], foot[s][1], 0.]
            out.append(dict(t=t, hips=(px, py, z), pitch=tp, roll=tr, hp=hp, hr=hr, yaw=yw, arm={s: (arm[s][0], arm[s][2]) for s in "LR"}, foot=f, alarm=alarm, sup=tuple(sup)))
    return out, steps
