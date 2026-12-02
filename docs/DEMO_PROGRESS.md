# Demo release plan — progress

Where the work on [DEMO_RELEASE_PLAN.md](DEMO_RELEASE_PLAN.md) stands. Everything marked *written* compiles
outside Unity (`perl tools/checkbuild/offunity.pl`) and has **not been run in the game** unless it says so.
Items marked *needs you* cannot be done from code alone.

## Week 1 — a releasable build
- Written: demo build (`Breaker ▸ Build ▸ Demo (Windows)`, `CiBuild.Demo`), `BREAKER_DEMO` / `BREAKER_DEV`
  (`BreakerBuild`), player log file (`BreakerLog`), version in the menu corner, first-launch graphics level,
  Recover vehicle in the pause menu (`VehicleRecovery`), itch.io job in CI, guard against rebuilding a map by accident.
- Done: the built demo scenes and prefabs are a release zip (`tools/assets/pack_demo.pl`, `fetch_demo.pl`), not in Git.
- Needs you: `BUTLER_API_KEY` and the Unity licence secrets in the repository settings; the IL2CPP module in Unity Hub;
  FMOD project registration and its logo for the credits.
- Not done: credits screen.

## Week 2 — no developer controls, rebinding
- Written: every key is a `Controls` action, rebindable in Settings ▸ Controls and shown on screen as set; clock
  keys, F5/F6/F1/TAB only in developer builds; debug tools left out of demo builds; `ReleaseRulesTests` (passing).
- Written: terrain layers blend by height (needs the map rebuilt, then `pack_demo.pl` again).
- Different from the plan: controls are Input System actions made in code, not the `InputSystem_Actions` asset.
  Gamepad buttons are fixed; only keys can be rebound, and there are no gamepad glyphs yet.

## Week 3 — playing together from the main menu
- Written: NEW GAME / PLAY TOGETHER (HOST with crew size, JOIN by address) in the main menu; no lobby, the session
  starts with the map (`SessionPlan`); crew state on the session (`ExpectedCrew`, `Present`, `CrewState`), sent to
  the guest; "WAITING FOR THE CREW 1/2" with the join address under the compass; nobody can drive off while
  waiting (parking brake held, no gear), with the driver's line as a subtitle; Pause ▸ Start without the others.
- Limits: the link still carries **two players** (host + one guest). Join codes, invites and relay need the
  network backend of week 4 (your Epic Developer Portal setup). Never tested over a real connection.
