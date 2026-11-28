# breaker²

*"Breaker, breaker…"* — a co-op off-road driving sim: heavy trucks, deep mud, and a cab where every switch works.
Scout car + hauler truck (+ rescue vehicle in 4-player), full-wheel tire physics, fully modelled engines, mud, weather, wind, tire damage, physical tools and walkie-talkies with real signal loss.

* Unity **6000.3 LTS**, HDRP 17.3, Input System, Fish-Net (Steamworks P2P)
* Docs: [Architecture](docs/ARCHITECTURE.md) · [Roadmap](docs/ROADMAP.md) · [M1 setup & testing](docs/M1_TESTING.md) · [Tuning](docs/TUNING.md)

## Quick start
1. `git lfs install`, then clone and open the folder in Unity Hub with 6000.3.x.
2. **Breaker ▸ M1 ▸ Build Tire Test Scene**, then press Play.
3. Hold **T** to start, **E** for first gear, **W** to drive. **F1/F2** open the debug overlay.

## Tests without Unity
The vehicle physics core is plain C#. On any machine with the .NET 8 SDK:
```bash
dotnet test tools/checkbuild/Tests
```

## Layout
```
Assets/_Project/Scripts/Core          Breaker.Core          pure C# (no UnityEngine)
Assets/_Project/Scripts/Vehicle/Sim   Breaker.Vehicle.Sim   pure C#: tire, suspension, engine, drivetrain
Assets/_Project/Scripts/Vehicle/Runtime Breaker.Vehicle     Unity: configs, contact sampler, controller, input, camera
Assets/_Project/Scripts/DebugTools    Breaker.DebugTools    overlay, dev camera
Assets/_Project/Scripts/Editor        Breaker.Editor        test scene builder
Assets/_Project/Tests/EditMode        EditMode tests
tools/                                meta generator, off-Unity compile/test harness
```
