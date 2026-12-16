"""Writes the placeholder sound set: WAVs, their import settings, one SoundSO each, and the library that lists them.

    python Tools/audio/generate_placeholder_sounds.py

Same output every run (fixed seeds, GUIDs made from the path). To replace a sound for good, give its SoundSO your own clips and
delete its row from SOUNDS, so a later run does not put the placeholder back.
"""
import hashlib
import os
import wave

import numpy as np

RATE = 48000
REPOSITORY = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CLIP_FOLDER = "Assets/Audio/Sfx/Placeholder"
SOUND_FOLDER = "Assets/ScriptableObjects/Sounds"
SOUND_SCRIPT_GUID = "2785113ef436443088d15b2939ebbb9e"
LIBRARY_SCRIPT_GUID = "c0790b32c187431d9fc4e2ad76c6da30"


# ---------- building blocks ----------

def seconds(length):
    return np.arange(int(length * RATE)) / RATE


def noise(random, length):
    return random.uniform(-1.0, 1.0, int(length * RATE))


def band(signal, low, high):
    """Keeps low..high Hz, with soft edges so short sounds do not ring."""
    spectrum = np.fft.rfft(signal)
    frequency = np.fft.rfftfreq(len(signal), 1.0 / RATE)
    gain = 1.0 / (1.0 + (frequency / max(high, 1.0)) ** 6)
    if low > 0:
        gain *= 1.0 - 1.0 / (1.0 + (frequency / low) ** 6)
    return np.fft.irfft(spectrum * gain, len(signal))


def decay(length, half_life, attack=0.002):
    time = seconds(length)
    return np.minimum(time / attack, 1.0) * 0.5 ** (time / half_life)


def sweep(length, start_hertz, end_hertz, curve=1.0):
    time = seconds(length)
    progress = (time / length) ** curve
    frequency = start_hertz * (end_hertz / start_hertz) ** progress
    return np.sin(2 * np.pi * np.cumsum(frequency) / RATE)


def ring(length, partials, half_life):
    """Struck metal or wood: (hertz, loudness) partials, the high ones dying first."""
    time = seconds(length)
    out = np.zeros(len(time))
    lowest = partials[0][0]
    for hertz, loudness in partials:
        out += loudness * np.sin(2 * np.pi * hertz * time) * 0.5 ** (time / (half_life * (lowest / hertz) ** 0.5))
    return out * np.minimum(time / 0.001, 1.0)


def place(length, *parts):
    """Lays (start_seconds, signal) parts on one track."""
    out = np.zeros(int(length * RATE))
    for start, signal in parts:
        first = int(start * RATE)
        count = min(len(signal), len(out) - first)
        if count > 0:
            out[first:first + count] += signal[:count]
    return out


def drive(signal, amount):
    return np.tanh(signal * amount) / np.tanh(amount)


def voice(random, length, pitch_start, pitch_end, vowels, roughness, breath):
    """A throat: a buzzing source through moving vowel resonances. vowels = list of (f1, f2, f3) passed through in turn."""
    time = seconds(length)
    progress = time / length
    wobble = np.interp(time, np.linspace(0, length, int(length * 14) + 2), random.uniform(-1, 1, int(length * 14) + 2))
    pitch = np.interp(progress, [0, 0.3, 1], [pitch_start, (pitch_start + pitch_end) / 2 * 1.08, pitch_end]) * (1 + 0.05 * roughness * wobble)
    phase = np.cumsum(pitch) / RATE
    buzz = 2 * (phase % 1.0) - 1
    buzz *= 1 - 0.45 * roughness * (np.sin(2 * np.pi * phase / 2) > 0)
    source = buzz + breath * random.uniform(-1, 1, len(time))
    out = np.zeros(len(time))
    position = progress * (len(vowels) - 1)
    for vowel_index, vowel in enumerate(vowels):
        weight = np.clip(1 - np.abs(position - vowel_index), 0, 1)
        for formant_index, hertz in enumerate(vowel):
            out += weight * band(source, hertz * 0.86, hertz * 1.14) / (1 + formant_index * 0.8)
    return out


# ---------- the sounds ----------

def footstep(random):
    thud = band(noise(random, 0.16), 50, 240) * decay(0.16, 0.022) * 2.2
    grit = band(noise(random, 0.16), 900, 4200) * decay(0.16, 0.018, 0.006) * random.uniform(0.25, 0.4)
    return thud + grit


def swing(random):
    length = random.uniform(0.2, 0.26)
    time = seconds(length)
    bell = np.exp(-((time - length * 0.5) / (length * 0.2)) ** 2)
    low, high = band(noise(random, length), 350, 900), band(noise(random, length), 900, 2600)
    mix = np.clip(time / length * 1.6, 0, 1)
    return (low * (1 - mix) + high * mix) * bell


def impact(random):
    body = sweep(0.22, random.uniform(150, 190), 48, 0.5) * decay(0.22, 0.04)
    slap = band(noise(random, 0.22), 500, 3200) * decay(0.22, 0.014)
    wet = band(noise(random, 0.22), 250, 900) * decay(0.22, 0.035, 0.012) * 0.7
    return drive(body * 0.8 + slap * 1.7 + wet * 1.4, 1.8)  # the slap carries it on small speakers


def hurt(random):
    pitch = random.uniform(125, 150)
    length = random.uniform(0.24, 0.32)
    return voice(random, length, pitch * 1.15, pitch * 0.8, [(650, 1100, 2500), (480, 900, 2400)], 0.5, 0.25) * decay(length, 0.11, 0.012)


def death(random):
    pitch = random.uniform(115, 140)
    cry = voice(random, 0.75, pitch * 1.25, pitch * 0.55, [(700, 1150, 2500), (560, 950, 2400), (380, 750, 2300)], 0.8, 0.35) * decay(0.75, 0.24, 0.02)
    fall = sweep(0.3, 95, 40) * decay(0.3, 0.06) * 0.6 + band(noise(random, 0.3), 80, 500) * decay(0.3, 0.05)
    return place(1.05, (0, cry / np.abs(cry).max()), (0.62, fall * 0.8))


def groan(random):
    length = random.uniform(1.0, 1.7)
    pitch = random.uniform(62, 88)
    vowels = [[(420, 800, 2200), (560, 950, 2300), (360, 700, 2200)], [(330, 720, 2100), (520, 880, 2300)], [(600, 1000, 2400), (400, 760, 2200)]]
    time = seconds(length)
    shape = np.sin(np.pi * np.clip(time / length, 0, 1)) ** 0.7
    return voice(random, length, pitch * random.uniform(0.9, 1.1), pitch * random.uniform(0.75, 1.15),
                 vowels[random.integers(len(vowels))], 1.0, 0.45) * shape


def fire_loop(random):
    length = 6.0
    roar = band(noise(random, length), 60, 420) * 0.35
    hiss = band(noise(random, length), 1500, 6000) * 0.035
    out = roar * (1 + 0.3 * np.sin(2 * np.pi * 2 / length * seconds(length) * 3)) + hiss
    for _ in range(46):
        crackle_length = random.uniform(0.008, 0.035)
        crackle = band(noise(random, 0.06), random.uniform(900, 2500), random.uniform(4000, 9000)) * decay(0.06, crackle_length / 3, 0.0005)
        first = random.integers(0, len(out))
        where = (first + np.arange(len(crackle))) % len(out)  # wraps, so the loop has no seam
        out[where] += crackle * random.uniform(0.25, 1.0) ** 2
    return out


def roll_whoosh(random):
    length = 0.42
    time = seconds(length)
    cloth = band(noise(random, length), 250, 1500) * np.exp(-((time - 0.17) / 0.1) ** 2)
    flutter = 1 + 0.5 * np.sin(2 * np.pi * 17 * time)
    return cloth * flutter


def roll_land(random):
    return place(0.3, (0, sweep(0.22, 110, 45) * decay(0.22, 0.04)), (0, band(noise(random, 0.28), 120, 1100) * decay(0.28, 0.045) * 0.8),
                 (0.07, band(noise(random, 0.2), 700, 3500) * decay(0.2, 0.04, 0.01) * 0.25))


def gunshot(random, length, boom_hertz, boom_half_life, crack_high, tail_half_life, tail_loudness):
    crack = band(noise(random, length), 400, crack_high) * decay(length, 0.016, 0.0005) * 1.6
    boom = sweep(length, boom_hertz, boom_hertz * 0.35, 0.4) * decay(length, boom_half_life, 0.001) * 1.2
    tail = band(noise(random, length), 90, 1100) * decay(length, tail_half_life, 0.004) * tail_loudness
    return drive(crack + boom + tail, 3.0)


def power_shot(random):
    shot = gunshot(random, 1.3, 130, 0.09, 8000, 0.2, 0.8)
    zap = sweep(0.5, 2600, 180, 0.6) * decay(0.5, 0.09) * (0.6 + 0.4 * np.sign(np.sin(2 * np.pi * 90 * seconds(0.5))))
    return place(1.3, (0, shot), (0, zap * 0.35))


def metal_click(random, hertz, loudness=1.0):
    tone = ring(0.08, [(hertz, 1), (hertz * 1.83, 0.7), (hertz * 2.91, 0.4)], 0.009)
    return loudness * (tone + band(noise(random, 0.08), 1500, 7000) * decay(0.08, 0.004, 0.0005))


def reload(random):
    slide = band(noise(random, 0.16), 1800, 5000) * np.sin(np.pi * seconds(0.16) / 0.16) * 0.25
    return place(0.75, (0, metal_click(random, 1300, 0.7)), (0.16, slide), (0.36, metal_click(random, 950)), (0.5, metal_click(random, 1700, 0.9)))


def dry_fire(random):
    return place(0.12, (0, metal_click(random, 2100, 0.6)), (0.028, metal_click(random, 1500)))


def clang(random):
    base = random.uniform(1050, 1250)
    tone = ring(0.9, [(base, 1), (base * 1.51, 0.8), (base * 2.32, 0.7), (base * 3.17, 0.5), (base * 4.6, 0.35)], 0.16)
    return tone + band(noise(random, 0.9), 2500, 9000) * decay(0.9, 0.008, 0.0005) * 1.5


def order_acknowledge(random):
    first = ring(0.16, [(587, 1), (1174, 0.35), (1761, 0.12)], 0.05)
    second = ring(0.24, [(880, 1), (1760, 0.3), (2640, 0.1)], 0.07)
    return place(0.34, (0, first * 0.8), (0.075, second))


def revive(random):
    out = [(0, band(noise(random, 1.5), 60, 130) * 0.0)]
    for start in np.sort(random.uniform(0, 0.55, 11)):
        arc = band(noise(random, 0.09), 1800, 9000) * decay(0.09, random.uniform(0.008, 0.022), 0.0005)
        out.append((start, arc * random.uniform(0.5, 1.1)))
    hum_time = seconds(0.8)
    hum = np.sign(np.sin(2 * np.pi * 100 * hum_time)) * np.sin(np.pi * hum_time / 0.8) ** 0.6
    out.append((0, band(hum, 80, 1600) * 0.35))
    out.append((0.5, sweep(0.35, 120, 45) * decay(0.35, 0.07) * 1.1))
    gasp_time = seconds(0.75)
    gasp = voice(random, 0.75, 85, 135, [(450, 1300, 2600), (700, 1200, 2500)], 0.9, 1.6)
    out.append((0.72, gasp / np.abs(gasp).max() * np.sin(np.pi * gasp_time / 0.75) ** 1.2 * 0.8))
    return place(1.5, *out)


def chop(random):
    base = random.uniform(310, 380)
    knock = ring(0.2, [(base, 1), (base * 1.72, 0.7), (base * 2.65, 0.4)], 0.022)
    bite = band(noise(random, 0.2), 900, 5000) * decay(0.2, 0.011, 0.0005) * 1.3
    return drive(knock + bite + sweep(0.2, 120, 60) * decay(0.2, 0.025) * 0.8, 1.5)


def mine(random):
    base = random.uniform(1900, 2500)
    chink = ring(0.35, [(base, 1), (base * 1.47, 0.8), (base * 2.2, 0.5)], 0.035)
    stone = band(noise(random, 0.35), 500, 3000) * decay(0.35, 0.02, 0.0005) * 1.4
    crumbs = [(random.uniform(0.07, 0.25), band(noise(random, 0.04), 1200, 4500) * decay(0.04, 0.006) * 0.3) for _ in range(4)]
    return place(0.35, (0, chink * 0.6 + stone), *crumbs)


def dig(random):
    push_time = seconds(0.2)
    push = band(noise(random, 0.2), 700, 3600) * np.sin(np.pi * push_time / 0.2) ** 2 * 0.7
    soil = band(noise(random, 0.28), 120, 900) * decay(0.28, 0.05, 0.008)
    return place(0.55, (0, push), (0.22, soil))


def scrap(random):
    parts = []
    for start in np.sort(random.uniform(0, 0.26, 5)):
        base = random.uniform(600, 2300)
        parts.append((start, ring(0.22, [(base, 1), (base * 1.39, 0.8), (base * 2.13, 0.6), (base * 3.3, 0.3)], 0.03) * random.uniform(0.4, 1.0)))
    parts.append((0, band(noise(random, 0.4), 1200, 6000) * decay(0.4, 0.06) * 0.35))
    return place(0.5, *parts)


def tree_fall(random):
    parts = []
    for crack_index in range(9):
        crack = band(noise(random, 0.05), 500, 4000) * decay(0.05, 0.008, 0.0005)
        parts.append((0.5 * (crack_index / 9) ** 0.7 + random.uniform(0, 0.03), crack * (0.4 + 0.07 * crack_index)))
    leaves_time = seconds(1.2)
    parts.append((0.1, band(noise(random, 1.2), 1500, 6500) * np.exp(-((leaves_time - 0.5) / 0.28) ** 2) * 0.5))
    parts.append((0.58, sweep(0.7, 85, 32) * decay(0.7, 0.13) * 1.6 + band(noise(random, 0.7), 60, 700) * decay(0.7, 0.09)))
    return drive(place(1.5, *parts), 1.5)


def building_placed(random):
    thump = sweep(0.35, 120, 45) * decay(0.35, 0.06) + band(noise(random, 0.35), 90, 900) * decay(0.35, 0.04) * 0.8
    parts = [(0, thump)]
    for start in (0.24, 0.39, 0.54):
        base = random.uniform(480, 560)
        parts.append((start, (ring(0.16, [(base, 1), (base * 1.9, 0.6), (base * 4.4, 0.5)], 0.018)
                              + band(noise(random, 0.16), 1000, 6000) * decay(0.16, 0.006, 0.0005)) * 0.7))
    return place(0.75, *parts)


def coins(random):
    parts = []
    for start in (0, random.uniform(0.05, 0.08), random.uniform(0.13, 0.18)):
        base = random.uniform(3100, 4300)
        parts.append((start, ring(0.35, [(base, 1), (base * 1.34, 0.7), (base * 1.93, 0.4)], 0.05) * random.uniform(0.5, 1)))
    return place(0.5, *parts)


def raid_warning(random):
    """A hand bell, struck five times."""
    parts = []
    for strike in range(5):
        bell = ring(1.6, [(523, 0.5), (1046, 1), (1255, 0.6), (1568, 0.5), (2093, 0.4), (2790, 0.25)], 0.36)
        parts.append((strike * 0.27, bell * (0.8 if strike % 2 else 1.0) + band(noise(random, 1.6), 2500, 8000) * decay(1.6, 0.004, 0.0005) * 0.5))
    return place(2.8, *parts)


def summon_ready(random):
    steam_time = seconds(0.7)
    steam = band(noise(random, 0.7), 2200, 9000) * np.minimum(steam_time / 0.03, 1) * 0.5 ** (steam_time / 0.14) * 0.6
    door = place(0.5, (0, sweep(0.3, 130, 50) * decay(0.3, 0.05)), (0, ring(0.4, [(290, 1), (431, 0.7), (760, 0.5), (1210, 0.3)], 0.06) * 0.7),
                 (0, band(noise(random, 0.2), 300, 2500) * decay(0.2, 0.012, 0.0005)))
    return place(0.95, (0, door), (0.1, steam))


# name, SoundType value, recipe, variations, then SoundSO settings:
# loudness = volumeRange, pitch = pitchRange, near/far in metres from what the camera looks at, most at once, gap between two
SOUNDS = [
    ("Footstep", 1, footstep, 5, dict(volume=(0.16, 0.24), pitch=(0.92, 1.1), priority=40, near=5, far=24, most=5, gap=0.07)),
    ("AttackSwing", 2, swing, 3, dict(volume=(0.4, 0.5), pitch=(0.92, 1.1), priority=110, near=8, far=35, most=4, gap=0.05)),
    ("AttackImpact", 3, impact, 4, dict(volume=(0.6, 0.75), pitch=(0.9, 1.1), priority=150, near=8, far=45, most=5, gap=0.05)),
    ("Hurt", 4, hurt, 3, dict(volume=(0.65, 0.75), pitch=(0.95, 1.05), priority=200, near=15, far=60, most=1, gap=0.2)),
    ("Death", 5, death, 3, dict(volume=(0.6, 0.7), pitch=(0.92, 1.08), priority=170, near=8, far=50, most=3, gap=0.12)),
    ("FireCrackle", 10, fire_loop, 1, dict(volume=(0.4, 0.4), priority=90, near=3, far=20, most=4, gap=0, loop=True, bus=1)),
    ("RollWhoosh", 13, roll_whoosh, 1, dict(volume=(0.45, 0.5), pitch=(0.95, 1.05), priority=180, near=15, far=40, most=2, gap=0.05)),
    ("RollLand", 14, roll_land, 1, dict(volume=(0.45, 0.5), pitch=(0.95, 1.05), priority=180, near=15, far=40, most=2, gap=0.05)),
    ("GunshotPistol", 15, lambda r: gunshot(r, 0.6, 190, 0.04, 8000, 0.09, 0.5), 2, dict(volume=(0.7, 0.8), pitch=(0.95, 1.06), priority=210, near=12, far=90, most=4, gap=0.05)),
    ("GunshotBlunderbuss", 16, lambda r: gunshot(r, 1.0, 120, 0.08, 5000, 0.17, 0.9), 2, dict(volume=(0.85, 0.95), pitch=(0.95, 1.05), priority=215, near=12, far=100, most=3, gap=0.05)),
    ("GunshotRifle", 17, lambda r: gunshot(r, 0.9, 160, 0.055, 9500, 0.16, 0.6), 2, dict(volume=(0.8, 0.9), pitch=(0.96, 1.05), priority=212, near=12, far=110, most=4, gap=0.05)),
    ("PowerShot", 18, power_shot, 1, dict(volume=(0.95, 1.0), priority=220, near=15, far=120, most=2, gap=0.05)),
    ("Reload", 19, reload, 1, dict(volume=(0.45, 0.5), pitch=(0.97, 1.03), priority=190, near=15, far=30, most=1, gap=0.1)),
    ("DryFire", 20, dry_fire, 1, dict(volume=(0.45, 0.5), priority=190, near=15, far=30, most=1, gap=0.1)),
    ("ParryClang", 21, clang, 2, dict(volume=(0.65, 0.7), pitch=(0.97, 1.04), priority=220, near=15, far=60, most=2, gap=0.05)),
    ("OrderAcknowledge", 22, order_acknowledge, 1, dict(volume=(0.3, 0.3), priority=230, most=1, gap=0.1, everywhere=True)),
    ("ReviveZombie", 23, revive, 1, dict(volume=(0.75, 0.8), pitch=(0.96, 1.05), priority=215, near=15, far=60, most=2, gap=0.1)),
    ("ZombieGroan", 24, groan, 6, dict(volume=(0.28, 0.4), pitch=(0.88, 1.12), priority=60, near=6, far=28, most=2, gap=1.2)),
    ("ChopWood", 25, chop, 4, dict(volume=(0.45, 0.55), pitch=(0.94, 1.07), priority=100, near=8, far=38, most=4, gap=0.06)),
    ("MineRock", 26, mine, 4, dict(volume=(0.4, 0.5), pitch=(0.94, 1.07), priority=100, near=8, far=38, most=4, gap=0.06)),
    ("DigEarth", 27, dig, 4, dict(volume=(0.45, 0.55), pitch=(0.94, 1.07), priority=100, near=8, far=32, most=4, gap=0.06)),
    ("ScrapRattle", 28, scrap, 4, dict(volume=(0.35, 0.45), pitch=(0.94, 1.07), priority=100, near=8, far=34, most=4, gap=0.06)),
    ("TreeFall", 29, tree_fall, 2, dict(volume=(0.75, 0.85), pitch=(0.94, 1.06), priority=160, near=10, far=60, most=2, gap=0.1)),
    ("BuildingPlaced", 30, building_placed, 1, dict(volume=(0.65, 0.7), pitch=(0.97, 1.03), priority=200, near=20, far=60, most=2, gap=0.1)),
    ("CoinClink", 31, coins, 3, dict(volume=(0.35, 0.4), pitch=(0.97, 1.04), priority=230, most=1, gap=0.15, everywhere=True)),
    ("RaidWarning", 32, raid_warning, 1, dict(volume=(0.6, 0.6), priority=255, most=1, gap=2, everywhere=True)),
    ("SummonReady", 33, summon_ready, 1, dict(volume=(0.55, 0.65), pitch=(0.95, 1.05), priority=180, near=15, far=60, most=2, gap=0.1)),
]


# ---------- writing ----------

def guid_for(asset_path):
    """Keeps the GUID an asset already has, so nothing that points at it breaks."""
    meta_path = os.path.join(REPOSITORY, asset_path + ".meta")
    if os.path.isfile(meta_path):
        with open(meta_path, encoding="utf-8") as meta_file:
            for line in meta_file:
                if line.startswith("guid: "):
                    return line[6:].strip()
    return hashlib.md5(("stitchpunk-placeholder-sound:" + asset_path).encode()).hexdigest()


def write_text(asset_path, text):
    absolute_path = os.path.join(REPOSITORY, asset_path)
    os.makedirs(os.path.dirname(absolute_path), exist_ok=True)
    with open(absolute_path, "w", encoding="utf-8", newline="\n") as text_file:
        text_file.write(text)


def write_folder_meta(folder_path):
    write_text(folder_path + ".meta", f"fileFormatVersion: 2\nguid: {guid_for(folder_path)}\nfolderAsset: yes\nDefaultImporter:\n"
               "  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")


def finish(signal, is_loop):
    signal = signal - signal.mean()
    if not is_loop:
        fade = min(len(signal) // 4, int(0.012 * RATE))
        signal[-fade:] *= np.linspace(1, 0, fade)
        signal[0] = 0
    return signal / np.abs(signal).max() * 0.89


def write_clip(asset_path, signal):
    absolute_path = os.path.join(REPOSITORY, asset_path)
    os.makedirs(os.path.dirname(absolute_path), exist_ok=True)
    with wave.open(absolute_path, "wb") as wave_file:
        wave_file.setnchannels(1)
        wave_file.setsampwidth(2)
        wave_file.setframerate(RATE)
        wave_file.writeframes((signal * 32767).astype("<i2").tobytes())
    # compressionFormat 2 = ADPCM: cheap to decode, and preloaded so the first shot is not late.
    write_text(asset_path + ".meta", f"""fileFormatVersion: 2
guid: {guid_for(asset_path)}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 2
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {{}}
  forceToMono: 0
  normalize: 1
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData: 
  assetBundleName: 
  assetBundleVariant: 
""")


def asset_header(script_guid, name, type_name):
    return f"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &11400000
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: 0}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {script_guid}, type: 3}}
  m_Name: {name}
  m_EditorClassIdentifier: StitchPunk.Data::{type_name}
"""


def write_asset_meta(asset_path):
    write_text(asset_path + ".meta", f"fileFormatVersion: 2\nguid: {guid_for(asset_path)}\nNativeFormatImporter:\n  externalObjects: {{}}\n"
               "  mainObjectFileID: 11400000\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")


def write_sound(name, sound_type, clip_paths, settings):
    asset_path = f"{SOUND_FOLDER}/{name}.asset"
    clips = "".join(f"  - {{fileID: 8300000, guid: {guid_for(path)}, type: 3}}\n" for path in clip_paths)
    volume, pitch = settings["volume"], settings.get("pitch", (1, 1))
    write_text(asset_path, asset_header(SOUND_SCRIPT_GUID, name, "SoundSO") + f"""  type: {sound_type}
  bus: {settings.get("bus", 0)}
  clipVariations:
{clips}  volumeRange: {{x: {volume[0]}, y: {volume[1]}}}
  pitchRange: {{x: {pitch[0]}, y: {pitch[1]}}}
  loop: {int(settings.get("loop", False))}
  priority: {settings["priority"]}
  heardEverywhere: {int(settings.get("everywhere", False))}
  minDistance: {settings.get("near", 1)}
  maxDistance: {settings.get("far", 30)}
  maxConcurrent: {settings["most"]}
  dedupWindow: {settings["gap"]}
""")
    write_asset_meta(asset_path)
    return asset_path


def add_to_library(sound_paths):
    library_path = f"{SOUND_FOLDER}/_SoundLibrary.asset"
    with open(os.path.join(REPOSITORY, library_path), encoding="utf-8") as library_file:
        text = library_file.read()
    for sound_path in sound_paths:
        if guid_for(sound_path) not in text:
            text = text.rstrip("\n") + f"\n  - {{fileID: 11400000, guid: {guid_for(sound_path)}, type: 2}}\n"
    write_text(library_path, text)


def main():
    write_folder_meta("Assets/Audio/Sfx")
    write_folder_meta(CLIP_FOLDER)
    sound_paths = []
    for name, sound_type, recipe, variations, settings in SOUNDS:
        clip_paths = []
        for variation in range(1, variations + 1):
            random = np.random.default_rng(sound_type * 1000 + variation)
            clip_path = f"{CLIP_FOLDER}/SFX_{name}_{variation:02d}.wav"
            write_clip(clip_path, finish(recipe(random), settings.get("loop", False)))
            clip_paths.append(clip_path)
        sound_paths.append(write_sound(name, sound_type, clip_paths, settings))
    add_to_library(sound_paths)
    print(f"{len(sound_paths)} sounds written")


if __name__ == "__main__":
    main()
