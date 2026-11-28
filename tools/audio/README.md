# Hauler audio

Two scripts, Python 3 and numpy only.

    python tools/audio/analyse_reference.py <folder of reference .wav>     # -> hauler_profile.json
    python tools/audio/generate_hauler_audio.py                            # -> Assets/_Project/Audio/Vehicles/Hauler

`analyse_reference.py` measures reference recordings and stores only numbers: spectral envelopes, the strength of
each engine order, how each band's noise pulses through an engine cycle, decay times. **Keep the recordings outside
the repository** (the ones used were library previews, which may not be redistributed); the profile is committed,
so the second script runs without them.

`generate_hauler_audio.py` builds every clip from that profile and a firing-order model. Output is deterministic.
Repeated one-shots are written in three takes (`gear_engage_1.wav` …). After regenerating, run
**Breaker ▸ Hauler ▸ Build Test Scene** so the prefab picks the clips up. See `docs/HAULER_TESTING.md` ("Sound").
