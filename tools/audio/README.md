# Hauler sound library

    python tools/audio/build_hauler_library.py <folder with the source recordings>

Cuts field recordings into the clips the game plays (`Assets/_Project/Audio/Vehicles/Hauler`) and writes
`library.json` beside them with the origin of each clip. Needs Python 3, numpy and ffmpeg. Nothing is synthesised.
Sources are matched by words in their file names; see the docstring. Keep the source recordings outside the
repository, and only ship clips cut from recordings you have a licence for.

After rebuilding, run **Breaker ▸ Hauler ▸ Build Test Scene** so the prefab picks the clips up.
