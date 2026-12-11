"""
程序化合成 VR 考古项目的音效（WAV 44.1kHz 单声道 16bit）。

不依赖外部音源，全部用 numpy 生成：
  - 挖掘/刷土：噪声整形 + 带通滤波 + 冲击包络
  - 打桩/连绳：短促的阻尼振荡（木/绳的材质感）
  - 罗盘/文物：带泛音的铃声 + 简易混响

每类都带轻微的随机变化，避免多次播放完全一样。
"""

import os
import wave
import struct
import numpy as np

SR = 44100
_HERE = os.path.dirname(os.path.abspath(__file__))
_PROJ = os.path.dirname(_HERE)
OUT = os.path.join(_PROJ, "Assets", "_Project", "Audio", "SFX")


# ---------------- 基础工具 ----------------

def env_ad(n, attack_frac=0.02, decay_pow=2.0):
    """快起慢落的包络。attack_frac 是 Attack 占比。"""
    a = max(1, int(n * attack_frac))
    e = np.ones(n)
    e[:a] = np.linspace(0.0, 1.0, a) ** 0.6
    tail = np.linspace(1.0, 0.0, n - a) ** decay_pow
    e[a:] = tail
    return e


def lowpass(x, cutoff, order=2):
    """简单一阶 IIR 低通串联（order 次）。"""
    a = np.exp(-2.0 * np.pi * cutoff / SR)
    y = x.copy()
    for _ in range(order):
        out = np.empty_like(y)
        prev = 0.0
        for i in range(len(y)):
            prev = (1 - a) * y[i] + a * prev
            out[i] = prev
        y = out
    return y


def highpass(x, cutoff, order=2):
    return x - lowpass(x, cutoff, order)


def bandpass(x, lo, hi, order=2):
    return highpass(lowpass(x, hi, order), lo, order)


def noise(n, seed):
    return np.random.default_rng(seed).normal(0.0, 1.0, n)


def normalize(x, peak=0.85):
    m = np.max(np.abs(x))
    if m < 1e-9:
        return x
    return x / m * peak


def fade_edges(x, ms=6):
    """首尾微淡入淡出，消除爆音。"""
    k = max(1, int(SR * ms / 1000))
    x = x.copy()
    if len(x) > 2 * k:
        x[:k] *= np.linspace(0, 1, k)
        x[-k:] *= np.linspace(1, 0, k)
    return x


def save(name, x):
    x = fade_edges(normalize(x))
    pcm = np.clip(x, -1.0, 1.0)
    pcm = (pcm * 32767).astype(np.int16)
    path = os.path.join(OUT, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    print("  wrote %-22s %5.2f s" % (name + ".wav", len(x) / SR))


# ---------------- 各类音效 ----------------

def dig_soil(seed, hardness=1.0, grain=1.0, dur=0.22):
    """
    铲子铲进沙土 —— 沙沙的颗粒感。

    沙子和泥土的区别
      泥土：有「噗」的闷响，低频为主
      沙子：几乎没有低频，全是无数细颗粒互相摩擦的中高频沙沙声

    所以这一版：
      1. 去掉低频正弦主体 —— 沙子不该有「咚」
      2. 主体是 1.5~7kHz 的带通噪声
      3. 关键：用随机脉冲调制，制造「一颗颗沙粒」的颗粒感，
         而不是一片平滑的噪声
      4. 短促（0.22 秒），快速衰减
    """
    n = int(SR * dur)
    t = np.arange(n) / SR

    # ---- 包络：起音稍快（15ms），然后自然衰减 ----
    attack = 0.015 / hardness
    rise = 1.0 - np.exp(-t / attack)
    fall = np.exp(-t * 16.0)
    env = rise * fall

    # ---- 沙粒颗粒：随机脉冲序列 ----
    #
    # 这是「沙沙」和「嘶嘶」的分界。
    # 纯噪声听起来是平滑的「嘶——」，像电流；
    # 沙子是无数颗粒在响，应该是一串细碎的「嚓嚓嚓」。
    #
    # 做法：生成一串随机间隔的极短脉冲（每颗沙粒一次），
    # 用它去调制噪声，就得到颗粒感。
    rng = np.random.default_rng(seed + 501)
    grain_mod = np.zeros(n)
    i = 0
    while i < n:
        # 每颗沙粒：
        #   位置随机散布，幅度随机（有的大有的小）
        pos = i + int(rng.integers(0, max(1, int(SR * 0.003))))
        if pos >= n:
            break
        amp = rng.uniform(0.35, 1.0)
        # 颗粒本身的衰减：极短，1~3ms
        grain_len = int(SR * rng.uniform(0.001, 0.003))
        g_t = np.arange(min(grain_len, n - pos)) / SR
        grain_mod[pos:pos + len(g_t)] += amp * np.exp(-g_t * 900.0)
        # 下一颗沙粒间隔 2~12ms，决定沙沙的密度
        i = pos + int(SR * rng.uniform(0.002, 0.012))

    # ---- 主体：中高频噪声（沙子的频段）----
    # 沙子摩擦的能量集中在 1.5k~5k 这一段。
    # 之前放到 7kHz 太高了，hi>7k 占到 45%，听起来是「嘶——」的电流声，
    # 不是「沙沙」。上限压到 5kHz，再用 4 阶低通兜住。
    sand = bandpass(noise(n, seed), 1500 / hardness, 5000 / hardness, 2)
    sand = highpass(sand, 1200 / hardness, 2)   # 削掉低频，确保没有闷响
    sand = lowpass(sand, 5200 / hardness, 4)    # 削掉极高频，去掉「嘶」的成分

    # ---- 把颗粒感叠上去 ----
    # 颗粒调制：基础噪声 + 沙粒脉冲，两者相乘
    # grain 参数控制颗粒强度，1.0 是默认
    modulation = 0.45 + 0.55 * np.clip(grain_mod * 2.2, 0.0, 1.0) * grain
    sand_layer = sand * env * modulation * 1.15

    # ---- 极轻的低频垫底 ----
    # 只给一点点「铲子压进土里」的重量感，
    # 幅度很小，不能盖过沙沙声（沙子本来就没多少低频）
    f0 = 120.0 / hardness
    body = np.sin(2 * np.pi * f0 * t) * env * 0.10

    x = sand_layer + body
    return x


def brush_soil(seed, dur=0.42):
    """刷子扫过浮土：没有低频冲击，全是高频沙沙，包络软。"""
    n = int(SR * dur)
    t = np.arange(n) / SR

    # 主层：中高频噪声，模拟毛刷摩擦
    b = bandpass(noise(n, seed), 1400, 7500, 2)
    b_env = env_ad(n, 0.12, 1.5)
    x = b * b_env

    # 加一点点有节奏的细颗粒，听起来像毛刷一根根扫过
    tick = bandpass(noise(n, seed + 5), 3200, 9000, 1)
    mod = 0.5 + 0.5 * np.sin(2 * np.pi * 42.0 * t + seed % 7)
    x += tick * mod * b_env * 0.35

    return x


def stake_hit(seed=1, dur=0.55):
    """
    木槌敲木桩 + 桩身入土的闷响。
    木头：中频阻尼振荡，衰减较快；入土：更低的补一层。
    """
    n = int(SR * dur)
    t = np.arange(n) / SR

    # 木头敲击的基频和两个泛音
    wood = np.zeros(n)
    for f, a, d in ((420.0, 1.0, 26.0), (695.0, 0.55, 34.0), (1180.0, 0.28, 46.0)):
        wood += a * np.sin(2 * np.pi * f * t) * np.exp(-t * d)

    # 敲击瞬间的木质脆响
    click = bandpass(noise(n, seed), 1800, 7000, 1) * np.exp(-t * 150.0) * 0.5

    # 入土的沉闷低频
    thud = np.sin(2 * np.pi * 72.0 * t) * np.exp(-t * 16.0) * 0.60

    return wood * 0.85 + click + thud


def rope_connect(seed=2, dur=0.45):
    """
    工程绳绷紧绕桩。
    先是绳皮摩擦的短噪声，然后是绷紧的「啪」——高频阻尼振荡。
    """
    n = int(SR * dur)
    t = np.arange(n) / SR

    # 摩擦层
    rub = bandpass(noise(n, seed), 700, 4200, 2) * env_ad(n, 0.05, 1.3) * 0.55

    # 绷紧的啪：出现在 0.12s 之后
    start = int(SR * 0.12)
    snap = np.zeros(n)
    tt = t[: n - start]
    burst = (
        np.sin(2 * np.pi * 820.0 * tt) * np.exp(-tt * 42.0)
        + 0.5 * np.sin(2 * np.pi * 1530.0 * tt) * np.exp(-tt * 58.0)
    )
    snap[start:] = burst
    snap[start:] += bandpass(noise(n - start, seed + 9), 2200, 8500, 1) * np.exp(-tt * 90.0) * 0.4

    return rub + snap * 0.9


def bell(freq, dur, decay, overtones=((1.0, 1.0), (2.76, 0.5), (5.4, 0.22), (8.9, 0.1))):
    """金属/玻璃钟声：非整数泛音比，衰减各不相同。"""
    n = int(SR * dur)
    t = np.arange(n) / SR
    x = np.zeros(n)
    for ratio, amp in overtones:
        x += amp * np.sin(2 * np.pi * freq * ratio * t) * np.exp(-t * decay / ratio ** 0.35)
    return x


def simple_reverb(x, delays=(0.031, 0.047, 0.071, 0.113), gains=(0.34, 0.26, 0.19, 0.12)):
    """几拍短反射，给铃声一点空间感（不需要真的卷积混响）。"""
    out = x.copy()
    for d, g in zip(delays, gains):
        s = int(SR * d)
        if s >= len(x):
            continue
        tail = np.zeros(len(x))
        tail[s:] = x[: len(x) - s] * g
        out += tail
    return out


def compass_confirm(seed=3, dur=1.05):
    """
    确认正北：清脆的仪器锁定音。
    两声上行的小铃，最后收干净 —— 像 GPS 定点成功。
    """
    n = int(SR * dur)
    x = np.zeros(n)

    # 第一声
    a = bell(1180.0, 0.35, 12.0)
    x[: len(a)] += a * 0.75

    # 第二声（略高，延迟 0.16s），给人「确认」的落点感
    off = int(SR * 0.16)
    b = bell(1570.0, 0.6, 8.0)
    end = min(n, off + len(b))
    x[off:end] += b[: end - off] * 0.9

    x = simple_reverb(x, delays=(0.043, 0.067, 0.097), gains=(0.2, 0.13, 0.08))
    return x


def artifact_discover(seed=4, dur=2.2):
    """
    发现文物：最有仪式感的一个。
    低音铺垫 + 上行琶音 + 长尾混响。
    """
    n = int(SR * dur)
    x = np.zeros(n)

    # 低音铺底（C3 附近的柔和正弦）
    t = np.arange(n) / SR
    pad = np.sin(2 * np.pi * 130.8 * t) * env_ad(n, 0.25, 2.2) * 0.30
    pad += np.sin(2 * np.pi * 196.0 * t) * env_ad(n, 0.25, 2.2) * 0.16

    # 三声上行的钟（C5 - E5 - G5）
    for i, f in enumerate((523.3, 659.3, 784.0)):
        note = bell(f, 1.4, 4.5)
        off = int(SR * (0.10 + 0.13 * i))
        end = min(n, off + len(note))
        x[off:end] += note[: end - off] * (0.55 - 0.06 * i)

    # 最后一记高音点缀
    spark = bell(1046.5, 1.0, 6.0)
    off = int(SR * 0.55)
    end = min(n, off + len(spark))
    x[off:end] += spark[: end - off] * 0.42

    x += pad
    x = simple_reverb(x, delays=(0.057, 0.089, 0.131, 0.197), gains=(0.32, 0.24, 0.17, 0.10))
    return x


# ---------------- 生成 ----------------

def main():
    os.makedirs(OUT, exist_ok=True)
    print("生成音效到: %s" % os.path.normpath(OUT))

    # 挖土（沙土）：3 个变体，颗粒密度和粗细不同，随机播放不会像重复。
    # 时长 0.18~0.24 秒，参考 MC 那种一下就没的手感。
    save("dig_soil_1", dig_soil(seed=11, hardness=1.00, grain=1.00, dur=0.22))
    save("dig_soil_2", dig_soil(seed=22, hardness=1.25, grain=1.35, dur=0.20))
    save("dig_soil_3", dig_soil(seed=33, hardness=0.90, grain=0.75, dur=0.24))

    # 刷子：2 个变体
    save("brush_soil_1", brush_soil(seed=44))
    save("brush_soil_2", brush_soil(seed=55, dur=0.38))

    # 打桩
    save("stake_hit", stake_hit())

    # 连绳
    save("rope_connect", rope_connect())

    # 罗盘确认
    save("compass_confirm", compass_confirm())

    # 文物出土
    save("artifact_discover", artifact_discover())

    print("完成，共 9 个文件。")


if __name__ == "__main__":
    main()
