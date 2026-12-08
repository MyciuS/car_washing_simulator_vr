# Makes the game's sound effects from scratch (filtered noise and tones, no recordings), as WAV files in
# Assets/Audio/Effects. Run it from the project folder:  python Tools/make_sounds.py
# Loops (spraying, scrubbing...) fade their ends into each other so they repeat without a click.
import math
import os
import random
import struct
import wave

RATE = 44100
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets", "Audio", "Effects")
os.makedirs(OUT, exist_ok=True)
rng = random.Random(7)


def noise(n):
    return [rng.uniform(-1.0, 1.0) for _ in range(n)]


def lowpass(x, cutoff):
    a = 1.0 - math.exp(-2 * math.pi * cutoff / RATE)
    y, out = 0.0, []
    for v in x:
        y += a * (v - y)
        out.append(y)
    return out


def highpass(x, cutoff):
    low = lowpass(x, cutoff)
    return [a - b for a, b in zip(x, low)]


def bandpass(x, lo, hi):
    return lowpass(highpass(x, lo), hi)


def tone(freq, seconds, harmonics=((1, 1.0),), decay=0.0, sweep_to=None):
    n = int(seconds * RATE)
    out, phase = [], 0.0
    for i in range(n):
        t = i / RATE
        f = freq if sweep_to is None else freq + (sweep_to - freq) * i / n
        phase += 2 * math.pi * f / RATE
        v = sum(a * math.sin(phase * h) for h, a in harmonics)
        out.append(v * (math.exp(-decay * t) if decay else 1.0))
    return out


def envelope(x, attack=0.005, release=0.05):
    n = len(x)
    a, r = int(attack * RATE), int(release * RATE)
    return [v * min(1.0, i / max(1, a)) * min(1.0, (n - i) / max(1, r)) for i, v in enumerate(x)]


def mix(*tracks):
    n = max(len(t) for t in tracks)
    return [sum(t[i] for t in tracks if i < len(t)) for i in range(n)]


def at(x, seconds, total):
    start = int(seconds * RATE)
    out = [0.0] * int(total * RATE)
    for i, v in enumerate(x):
        if start + i < len(out):
            out[start + i] += v
    return out


def wobble(x, rate, depth, phase=0.0):
    return [v * (1 - depth + depth * (0.5 + 0.5 * math.sin(2 * math.pi * rate * i / RATE + phase))) for i, v in enumerate(x)]


def loopable(x, fade=0.25):
    """Crossfade the end into the start so the sound loops smoothly."""
    f = int(fade * RATE)
    body = x[:len(x) - f]
    for i in range(f):
        k = i / f
        body[i] = body[i] * k + x[len(x) - f + i] * (1 - k)
    return body


def save(name, x, volume=0.8):
    peak = max(1e-6, max(abs(v) for v in x))
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, v / peak * volume)) * 32767)) for v in x))
    print("made", name, round(len(x) / RATE, 2), "s")


# --- loops ---------------------------------------------------------------------------------------
save("Water Spray", loopable(wobble(mix(highpass(noise(RATE * 3), 1800), [v * 0.4 for v in bandpass(noise(RATE * 3), 300, 900)]), 7, 0.15)), 0.7)

foam = [v * 0.8 for v in bandpass(noise(RATE * 3), 250, 1400)]
for k in range(70):                                       # bubbles popping in the foam
    f0 = rng.uniform(500, 1600)
    foam = mix(foam, at(envelope(tone(f0, 0.03, decay=90, sweep_to=f0 * 1.6), 0.001, 0.01), rng.uniform(0, 2.9), 3))
save("Foam Spray", loopable(wobble(foam, 5, 0.2)), 0.6)

save("Spray Bottle", loopable(wobble(bandpass(noise(RATE * 2), 2500, 7000), 12, 0.35)), 0.5)
save("Sponge Scrub", loopable(wobble(mix(bandpass(noise(RATE * 2), 300, 1400), [v * 0.5 for v in lowpass(noise(RATE * 2), 200)]), 5.5, 0.7)), 0.6)
save("Brush Scrub", loopable(wobble(bandpass(noise(RATE * 2), 2000, 7000), 9, 0.75)), 0.5)
save("Towel Wipe", loopable(wobble(lowpass(noise(RATE * 2), 900), 2.5, 0.8)), 0.5)

# --- one shots -----------------------------------------------------------------------------------
splash = envelope([v * math.exp(-i / RATE * 7) for i, v in enumerate(lowpass(noise(int(RATE * 0.7)), 2500))], 0.002, 0.1)
for k in range(8):
    f0 = rng.uniform(700, 1500)
    splash = mix(splash, at(envelope(tone(f0, 0.04, decay=60, sweep_to=f0 * 1.8), 0.001, 0.02), rng.uniform(0.05, 0.5), 0.7))
save("Splash", splash, 0.8)

click = mix(envelope(tone(2200, 0.03, decay=180), 0.0005, 0.01), envelope(tone(140, 0.05, decay=80), 0.0005, 0.02))
save("Click", click, 0.7)

ching = at(envelope(lowpass(noise(int(RATE * 0.08)), 6000), 0.001, 0.05), 0.0, 1.2)
bell = ((1, 1.0), (2.76, 0.35), (5.4, 0.15))
ching = mix(ching, at(tone(1318, 0.9, bell, decay=5), 0.06, 1.2), at(tone(1760, 0.9, bell, decay=4.5), 0.16, 1.2))
save("Purchase", envelope(ching, 0.001, 0.2), 0.75)

save("Denied", mix(envelope(tone(190, 0.16, ((1, 1), (3, 0.4), (5, 0.2))), 0.005, 0.03),
                   at(envelope(tone(150, 0.22, ((1, 1), (3, 0.4), (5, 0.2))), 0.005, 0.05), 0.19, 0.45)), 0.6)

coins = [0.0] * int(RATE * 0.9)
for k in range(6):
    f0 = rng.uniform(2600, 3600)
    coins = mix(coins, at(envelope(tone(f0, 0.25, ((1, 1), (2.4, 0.4)), decay=18), 0.001, 0.05), 0.06 * k + rng.uniform(0, 0.03), 0.9))
save("Money", mix(coins, at(tone(1568, 0.6, bell, decay=6), 0.3, 0.9)), 0.7)

bite = [0.0] * int(RATE * 0.35)
for k in range(4):
    bite = mix(bite, at(envelope(bandpass(noise(int(RATE * 0.05)), 900, 5000), 0.001, 0.03), 0.02 + 0.07 * k, 0.35))
save("Bite", bite, 0.7)

save("Sip", mix(envelope(lowpass(noise(int(RATE * 0.35)), 500), 0.05, 0.1),
                at(envelope(tone(320, 0.12, decay=10, sweep_to=150), 0.01, 0.04), 0.18, 0.45)), 0.7)

glug = [0.0] * int(RATE * 1.4)
for k in range(6):
    glug = mix(glug, at(envelope(tone(260 - 12 * k, 0.11, ((1, 1), (2, 0.3)), decay=14, sweep_to=150), 0.004, 0.04), 0.06 + 0.2 * k, 1.4))
glug = mix(glug, [v * 0.15 for v in lowpass(noise(int(RATE * 1.4)), 700)])
save("Refill", envelope(glug, 0.01, 0.2), 0.75)

save("Empty", envelope(bandpass(noise(int(RATE * 0.25)), 1500, 4000), 0.002, 0.15), 0.4)

notes = [523, 659, 784, 1046]
unlock = [0.0] * int(RATE * 1.6)
for k, f in enumerate(notes):
    unlock = mix(unlock, at(tone(f, 0.9, bell, decay=4), 0.12 * k, 1.6))
save("Unlock", envelope(unlock, 0.002, 0.3), 0.75)

door = wobble(mix(lowpass(noise(int(RATE * 2.6)), 180), [v * 0.35 for v in bandpass(noise(int(RATE * 2.6)), 800, 2500)]), 14, 0.5)
save("Garage Door", envelope(door, 0.2, 0.4), 0.7)

save("Job Accepted", envelope(mix(tone(880, 0.25, bell, decay=8), at(tone(1175, 0.35, bell, decay=7), 0.1, 0.45)), 0.002, 0.1), 0.6)
