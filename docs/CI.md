# CI

`.github/workflows/ci.yml` runs on every push to `main`, `Development` or a `claude/**` branch, on pull requests, and on demand.

| Job | Needs a Unity licence | What it does |
|---|---|---|
| Sim tests (no Unity) | no | Compiles `Core` and `Vehicle.Sim` with the .NET SDK and runs the EditMode tests. |
| Unity EditMode tests | yes | Runs the same tests inside Unity 6000.3.29f1 (GameCI). |
| Windows build (.exe) | yes | Generates the hauler test scene (`CiBuild.Windows`), builds `StandaloneWindows64` and uploads it as the `breaker2-windows` artifact. Needs the truck FBX in the repo (Git LFS). |

Without the secrets below, the two Unity jobs are skipped and the run still passes.

## Unity licence (Personal)

1. On your own machine, open Unity Hub, sign in, then Preferences → Licenses → Add → *Get a free personal license*.
2. Find the licence file: `C:\ProgramData\Unity\Unity_lic.ulf` (Windows),
   `/Library/Application Support/Unity/Unity_lic.ulf` (macOS), `~/.local/share/unity3d/Unity/Unity_lic.ulf` (Linux).
3. In GitHub: repository → Settings → Secrets and variables → Actions → New repository secret. Add three:
   * `UNITY_LICENSE`: the whole contents of the `.ulf` file
   * `UNITY_EMAIL`: your Unity account email
   * `UNITY_PASSWORD`: your Unity account password

Never commit the `.ulf` file or paste it anywhere but that form. A paid licence uses `UNITY_SERIAL` instead of
`UNITY_LICENSE`; see https://game.ci/docs/github/activation.

## Getting the build

Actions tab → the run → Artifacts → `breaker2-windows`. Artifacts are kept for 14 days.

The Unity version is set once, as `UNITY_VERSION` at the top of the workflow, because the repo has no
`ProjectSettings/ProjectVersion.txt` for GameCI to read. Commit that file (Unity writes it when the project is
opened) or keep the variable in step with the editor you use.
