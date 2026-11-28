# Hauler audio

`generate_hauler_audio.py` synthesises every sound of the hauler into `Assets/_Project/Audio/Vehicles/Hauler`
and the smoke puff texture into `Assets/_Project/Art/Effects`. It needs Python 3 and numpy, nothing else:

    python tools/audio/generate_hauler_audio.py

The output is deterministic (fixed seed). Nothing is sampled from a recording. See the docstring for how the
engine is built from its firing order, and `docs/HAULER_TESTING.md` ("Sound") for how the game plays the clips.
After regenerating, run **Breaker ▸ Hauler ▸ Build Test Scene** so the prefab picks the clips up.
