"""Trailer encoding (run inside Blender): generates the soundtrack with numpy (drone, impacts on the cuts,
braams, riser, final hit) and encodes the Unity-rendered JPG frames + audio into an MP4 with the VSE."""
import bpy, os, math, wave
import numpy as np

PROJ = r"C:\Users\HYUNA\Desktop\원소 수집 게임\monster fusion"
FRAMES = os.path.join(PROJ, "Trailer", "frames")
WAV = os.path.join(PROJ, "Trailer", "soundtrack.wav")
OUT = os.path.join(PROJ, "Trailer", "MonsterFusion_Trailer.mp4")
SR, LEN, FPS = 48000, 60.0, 30


def _lowpass(x, cutoff):
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    X *= 1 / (1 + (f / cutoff) ** 4)
    return np.fft.irfft(X, len(x))


def _conv(x, ir):
    n = len(x) + len(ir)
    m = 1 << (n - 1).bit_length()
    return np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(ir, m), m)[:len(x)]


def soundtrack():
    n = int(SR * LEN)
    t = np.arange(n) / SR
    rng = np.random.default_rng(5)
    L = np.zeros(n); R = np.zeros(n)

    def add(sig, at, pan=0.0, gain=1.0):
        i = int(at * SR); j = min(n, i + len(sig))
        if i >= n: return
        L[i:j] += sig[:j - i] * gain * (1 - pan) * .5 ** .5 * 1.4
        R[i:j] += sig[:j - i] * gain * (1 + pan) * .5 ** .5 * 1.4

    # drone: low D/A with a slow swell; quiet in the lab, strongest in the battle
    level = np.interp(t, [0, 6, 21, 27, 32, 45, 52, 53, 60], [.25, .45, .55, .3, .6, .75, .9, .2, .0])
    drone = (np.sin(2 * np.pi * 36.7 * t) + .7 * np.sin(2 * np.pi * 55.0 * t + 1) + .4 * np.sin(2 * np.pi * 73.6 * t * (1 + .002 * np.sin(t * .3))))
    drone *= .5 + .5 * np.sin(2 * np.pi * t / 7.0) ** 2
    wind = _lowpass(rng.standard_normal(n), 380) * 2.2
    L += (drone * .16 + wind * .1) * level; R += (drone * .16 + np.roll(wind, 2400) * .1) * level

    def impact(size=1.0):
        d = int(SR * 2.4); tt = np.arange(d) / SR
        f = 35 + 70 * np.exp(-tt * 9)
        body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-tt * 1.8)
        noise = _lowpass(rng.standard_normal(d), 2500) * np.exp(-tt * 14) * .8
        return np.tanh((body + noise) * 1.6 * size) * .7

    def braam(dur=3.2, root=49.0):
        d = int(SR * dur); tt = np.arange(d) / SR
        env = np.minimum(1, tt / .25) * np.exp(-np.maximum(0, tt - dur * .55) * 2.2)
        s = sum(np.sin(2 * np.pi * root * k * tt * (1 + .003 * (k % 3 - 1))) / k for k in range(1, 14))
        s += .5 * sum(np.sin(2 * np.pi * root * 1.5 * k * tt) / (k * 1.6) for k in range(1, 8))
        return np.tanh(s * 1.4) * env * .55

    def riser(dur=3.0):
        d = int(SR * dur); tt = np.arange(d) / SR
        k = tt / dur
        noise = _lowpass(rng.standard_normal(d), 3000) * k ** 2
        tone = np.sin(2 * np.pi * np.cumsum(200 + 900 * k ** 2) / SR) * k ** 3 * .3
        return (noise * .5 + tone) * .6

    def heartbeat():
        d = int(SR * .5); tt = np.arange(d) / SR
        return np.sin(2 * np.pi * 48 * tt) * np.exp(-tt * 11) * .9

    for at, g in [(6, 1.0), (11, .9), (13.6, 1.1), (16, .9), (18.5, 1.0), (21, .8), (27, .6), (32, 1.1), (45, .9)]:
        add(impact(g), at, rng.uniform(-.3, .3), g)
    for at in (38.3, 39.05, 39.8, 34.8, 37.6):
        add(impact(.6), at, rng.uniform(-.5, .5), .55)
    add(impact(1.3), 42.0, 0, 1.2)                      # boss slam
    add(braam(3.4, 49), 6.05, -.1, .9)
    add(braam(3.0, 46.2), 18.55, .1, .9)
    add(braam(4.5, 43.6), 53.2, 0, 1.1)
    add(riser(3.0), 49.0, 0, .9)
    add(impact(1.5), 53.2, 0, 1.3)
    for k in range(10):                                  # heartbeat under the lab shots
        add(heartbeat(), 21.6 + k * 1.05, 0, .55); add(heartbeat(), 21.85 + k * 1.05, 0, .35)
    ir = rng.standard_normal(int(SR * 2.2)) * np.exp(-np.arange(int(SR * 2.2)) / SR * 2.6) * .06
    L += _conv(L, ir); R += _conv(R, np.roll(ir, 997))
    fade = np.clip((LEN - t) / 1.5, 0, 1) * np.clip(t / .4, 0, 1)
    L *= fade; R *= fade
    peak = max(np.abs(L).max(), np.abs(R).max(), 1e-6)
    st = (np.stack([L, R], 1) / peak * .89 * 32767).astype(np.int16)
    os.makedirs(os.path.dirname(WAV), exist_ok=True)
    with wave.open(WAV, "wb") as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(st.tobytes())
    return WAV


def encode():
    soundtrack()
    files = sorted(f for f in os.listdir(FRAMES) if f.endswith(".jpg"))
    scn = bpy.data.scenes.get("Trailer") or bpy.data.scenes.new("Trailer")
    scn.render.resolution_x, scn.render.resolution_y, scn.render.resolution_percentage = 1920, 1080, 100
    scn.render.fps = FPS
    scn.frame_start, scn.frame_end = 1, len(files)
    se = scn.sequence_editor_create()
    coll = se.strips if hasattr(se, "strips") else se.sequences
    for s in list(coll):
        coll.remove(s)
    img = coll.new_image("frames", os.path.join(FRAMES, files[0]), 1, 1)
    for f in files[1:]:
        img.elements.append(f)
    coll.new_sound("music", WAV, 2, 1)
    ims = scn.render.image_settings
    try:
        ims.media_type = "VIDEO"
    except Exception:
        pass
    ims.file_format = "FFMPEG"
    ff = scn.render.ffmpeg
    ff.format = "MPEG4"; ff.codec = "H264"; ff.constant_rate_factor = "HIGH"; ff.ffmpeg_preset = "GOOD"
    ff.audio_codec = "AAC"; ff.audio_bitrate = 192; ff.audio_channels = "STEREO"; ff.audio_mixrate = SR
    scn.render.filepath = OUT
    win = bpy.context.window_manager.windows[0]
    prev = win.scene
    win.scene = scn
    try:
        with bpy.context.temp_override(window=win, scene=scn):
            bpy.ops.render.render(animation=True, scene=scn.name)
    finally:
        win.scene = prev
    return OUT, len(files)
