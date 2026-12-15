"""Synthesises the placeholder weather clips (Weather_System.md 3.2, DECISION 6) into Assets/Audio/Weather/Placeholder/.

numpy only (no scipy) and the standard-library wave module. Noise is shaped in the frequency domain, so a filtered
loop is already circular; the loops also get an end-to-start crossfade so any edit keeps them seamless.
Deterministic: the same seed always writes the same bytes. Run from anywhere:
    python Tools/devloop/audio/make_weather_placeholders.py
"""

import os
import wave

import numpy

SAMPLE_RATE = 44100
PEAK_LEVEL = 0.89  # about -1 dBFS
REPOSITORY_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUTPUT_FOLDER = os.path.join(REPOSITORY_ROOT, "Assets", "Audio", "Weather", "Placeholder")


def seconds_to_samples(seconds: float) -> int:
    return int(round(seconds * SAMPLE_RATE))


def shaped_noise(sample_count: int, generator: numpy.random.Generator, gain_for_frequency) -> numpy.ndarray:
    """White noise filtered by a gain curve in the frequency domain (circular, so it loops without a seam)."""
    white_noise = generator.standard_normal(sample_count)
    spectrum = numpy.fft.rfft(white_noise)
    frequencies = numpy.fft.rfftfreq(sample_count, 1.0 / SAMPLE_RATE)
    shaped = numpy.fft.irfft(spectrum * gain_for_frequency(frequencies), n=sample_count)
    return shaped / (numpy.max(numpy.abs(shaped)) + 1e-12)


def low_pass_gain(cutoff_hertz: float, order: int = 2):
    return lambda frequencies: 1.0 / numpy.sqrt(1.0 + (frequencies / cutoff_hertz) ** (2 * order))


def band_gain(low_cut_hertz: float, high_cut_hertz: float, order: int = 2):
    def gain(frequencies: numpy.ndarray) -> numpy.ndarray:
        safe_frequencies = numpy.maximum(frequencies, 1e-3)
        high_pass = 1.0 / numpy.sqrt(1.0 + (low_cut_hertz / safe_frequencies) ** (2 * order))
        low_pass = 1.0 / numpy.sqrt(1.0 + (frequencies / high_cut_hertz) ** (2 * order))
        return high_pass * low_pass
    return gain


def one_pole_low_pass(signal: numpy.ndarray, cutoff_hertz: float) -> numpy.ndarray:
    """Recursive one-pole smoother, for slow control envelopes only (it runs as a Python loop)."""
    coefficient = 1.0 - numpy.exp(-2.0 * numpy.pi * cutoff_hertz / SAMPLE_RATE)
    smoothed = numpy.empty_like(signal)
    running_value = float(signal[0])
    for sample_index in range(len(signal)):
        running_value += coefficient * (float(signal[sample_index]) - running_value)
        smoothed[sample_index] = running_value
    return smoothed


def gaussian_lump(time_seconds: numpy.ndarray, centre_seconds: float, width_seconds: float) -> numpy.ndarray:
    return numpy.exp(-0.5 * ((time_seconds - centre_seconds) / width_seconds) ** 2)


def crossfade_into_loop(signal: numpy.ndarray, loop_sample_count: int) -> numpy.ndarray:
    """signal is loop_sample_count plus a tail; the tail fades out over the loop's head so the end runs into the start."""
    crossfade_sample_count = len(signal) - loop_sample_count
    looped = signal[:loop_sample_count].copy()
    fade_in = numpy.sin(numpy.linspace(0.0, numpy.pi / 2.0, crossfade_sample_count)) ** 2
    looped[:crossfade_sample_count] = looped[:crossfade_sample_count] * fade_in + signal[loop_sample_count:] * (1.0 - fade_in)
    return looped


def normalise(signal: numpy.ndarray, peak_level: float = PEAK_LEVEL) -> numpy.ndarray:
    return signal * (peak_level / (numpy.max(numpy.abs(signal)) + 1e-12))


def write_mono_wav(file_name: str, signal: numpy.ndarray) -> None:
    clipped = numpy.clip(signal, -1.0, 1.0)
    pcm_samples = numpy.round(clipped * 32767.0).astype("<i2")
    output_path = os.path.join(OUTPUT_FOLDER, file_name)
    with wave.open(output_path, "wb") as wav_file:
        wav_file.setnchannels(1)
        wav_file.setsampwidth(2)
        wav_file.setframerate(SAMPLE_RATE)
        wav_file.writeframes(pcm_samples.tobytes())
    print(f"wrote {os.path.relpath(output_path, REPOSITORY_ROOT)}  {len(signal) / SAMPLE_RATE:.2f} s")


def make_thunder_close(generator: numpy.random.Generator) -> numpy.ndarray:
    sample_count = seconds_to_samples(4.0)
    time_seconds = numpy.arange(sample_count) / SAMPLE_RATE

    # The crack: bright noise in three quick bursts with very short decays.
    crack_noise = shaped_noise(sample_count, generator, band_gain(700.0, 9000.0))
    crack_envelope = numpy.zeros(sample_count)
    for burst_start_seconds, burst_level, burst_decay_seconds in ((0.0, 1.0, 0.035), (0.045, 0.7, 0.03), (0.11, 0.5, 0.05)):
        after_burst = numpy.clip(time_seconds - burst_start_seconds, 0.0, None)
        crack_envelope += numpy.where(time_seconds >= burst_start_seconds, burst_level * numpy.exp(-after_burst / burst_decay_seconds), 0.0)
    crack = crack_noise * crack_envelope

    # The rumble: dark noise that swells in fast then rolls away, with a few lumps so it does not decay smoothly.
    rumble_noise = shaped_noise(sample_count, generator, low_pass_gain(160.0, order=3))
    rumble_envelope = (1.0 - numpy.exp(-time_seconds / 0.08)) * numpy.exp(-time_seconds / 1.1)
    for _lump_number in range(4):
        rumble_envelope += 0.35 * gaussian_lump(time_seconds, generator.uniform(0.3, 2.4), generator.uniform(0.12, 0.3)) * numpy.exp(-time_seconds / 1.6)
    rumble = rumble_noise * rumble_envelope

    tail_fade = numpy.clip((4.0 - time_seconds) / 0.4, 0.0, 1.0)
    return normalise((0.8 * crack + 1.0 * rumble) * tail_fade)


def make_thunder_far(generator: numpy.random.Generator) -> numpy.ndarray:
    sample_count = seconds_to_samples(6.0)
    time_seconds = numpy.arange(sample_count) / SAMPLE_RATE
    rumble_noise = shaped_noise(sample_count, generator, low_pass_gain(95.0, order=3))
    mumble_noise = shaped_noise(sample_count, generator, band_gain(60.0, 260.0))

    rolling_envelope = numpy.zeros(sample_count)
    for _lump_number in range(7):
        centre_seconds = generator.uniform(0.6, 4.2)
        rolling_envelope += generator.uniform(0.4, 1.0) * gaussian_lump(time_seconds, centre_seconds, generator.uniform(0.25, 0.6))
    overall_shape = (1.0 - numpy.exp(-time_seconds / 0.5)) * numpy.clip((6.0 - time_seconds) / 2.0, 0.0, 1.0)
    rolling_envelope = (0.35 + rolling_envelope) * overall_shape
    return normalise((rumble_noise + 0.3 * mumble_noise) * rolling_envelope, peak_level=0.75)


def make_rain_loop(generator: numpy.random.Generator) -> numpy.ndarray:
    loop_sample_count = seconds_to_samples(8.0)
    crossfade_sample_count = seconds_to_samples(0.5)
    sample_count = loop_sample_count + crossfade_sample_count

    hiss = shaped_noise(sample_count, generator, lambda frequencies: band_gain(350.0, 7000.0)(frequencies) / numpy.sqrt(numpy.maximum(frequencies, 50.0) / 50.0))
    hiss_wobble = 1.0 + 0.08 * one_pole_low_pass(generator.standard_normal(sample_count), 1.5) * 25.0

    # Sparse droplet ticks: short decaying sine bursts at random pitches, about 18 a second.
    ticks = numpy.zeros(sample_count)
    tick_length = seconds_to_samples(0.012)
    tick_time_seconds = numpy.arange(tick_length) / SAMPLE_RATE
    tick_count = int(18 * sample_count / SAMPLE_RATE)
    for _tick_number in range(tick_count):
        start_index = int(generator.integers(0, sample_count - tick_length))
        pitch_hertz = generator.uniform(1800.0, 5200.0)
        decay_seconds = generator.uniform(0.0015, 0.004)
        ticks[start_index:start_index + tick_length] += generator.uniform(0.15, 0.6) * numpy.sin(2.0 * numpy.pi * pitch_hertz * tick_time_seconds) * numpy.exp(-tick_time_seconds / decay_seconds)

    rain = 0.55 * hiss * hiss_wobble + 0.35 * ticks
    return normalise(crossfade_into_loop(rain, loop_sample_count), peak_level=0.7)


def make_wind_loop(generator: numpy.random.Generator) -> numpy.ndarray:
    loop_sample_count = seconds_to_samples(10.0)
    crossfade_sample_count = seconds_to_samples(1.0)
    sample_count = loop_sample_count + crossfade_sample_count
    time_seconds = numpy.arange(sample_count) / SAMPLE_RATE

    dark_noise = shaped_noise(sample_count, generator, low_pass_gain(260.0, order=2))
    bright_noise = shaped_noise(sample_count, generator, band_gain(300.0, 1400.0))
    # Gust swell from whole cycles per loop length, so it repeats exactly every 10 s.
    gust = numpy.zeros(sample_count)
    for cycles_per_loop, amplitude in ((1, 0.5), (2, 0.3), (3, 0.2)):
        phase = generator.uniform(0.0, 2.0 * numpy.pi)
        gust += amplitude * numpy.sin(2.0 * numpy.pi * cycles_per_loop * time_seconds / 10.0 + phase)
    gust01 = (gust - gust.min()) / (gust.max() - gust.min())

    wind = dark_noise * (0.45 + 0.55 * gust01) + bright_noise * (0.1 + 0.5 * gust01 ** 2)
    return normalise(crossfade_into_loop(wind, loop_sample_count), peak_level=0.7)


def main() -> None:
    os.makedirs(OUTPUT_FOLDER, exist_ok=True)
    generator = numpy.random.default_rng(20261215)
    write_mono_wav("Thunder_Close.wav", make_thunder_close(generator))
    write_mono_wav("Thunder_Far.wav", make_thunder_far(generator))
    write_mono_wav("Rain_Loop.wav", make_rain_loop(generator))
    write_mono_wav("Wind_Loop.wav", make_wind_loop(generator))


if __name__ == "__main__":
    main()
