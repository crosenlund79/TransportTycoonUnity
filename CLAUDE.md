# TransportTycoonUnity — Agent Guide

This repository is the development foundation only. No gameplay or gameplay architecture exists yet.
The game design and architecture arrive with a separate development commission. Don't import code
from other projects.

## Environment

| Item | Value |
|------|-------|
| Unity Editor | 6000.3.30f1 (Unity 6.3) |
| Render pipeline | URP 17.3.0 (PC + Mobile assets in `Assets/Settings/`) |
| Input | Input System 1.20.1 (`Assets/InputSystem_Actions.inputactions`) |
| Agent control | `com.unity.pipeline` 1.0.1, Unity CLI (`unity`) 1.3.0 |
| Tests | `com.unity.test-framework` 1.6.0 |
| Build target | Windows x64 (StandaloneWindows64), verified building |
| Tooling | Python 3.13, Git 2.37, Git LFS 3.2 |
| Remote | https://github.com/crosenlund79/TransportTycoonUnity.git (`main`) |

Project settings that must stay as they are:
- **Asset Serialization: Force Text** (`EditorSettings.m_SerializationMode: 2`), so YAML diffs and merges work.
- **Version Control: Visible Meta Files.** Always commit `.meta` files together with their assets.
- **Run In Background: on** (`PlayerSettings.runInBackground`), so Play Mode keeps running when the Editor is not focused.
- **Editor auto-tick: on** (`unity command editor set_auto_tick --enabled true`, persisted), so the Editor compiles and updates while unfocused.

## Driving the Editor

Always target the Editor by project path, or run from the project root:

```bash
unity status --until-ready                        # wait for the Editor server (port 7800 range)
unity command editor status                       # state, compiling, play mode, blocked_by_dialog
unity command script recompile                    # then poll:
unity command script recompile_status             # until completed / up_to_date
unity command console status                      # groundTruth.consoleErrors must be 0
unity command console get --level error
unity command test run --mode editor [--filter X]
unity command editor.playmode start|stop
```

- Scratch or builder C# goes in `AgentScripts/` (git-ignored, outside `Assets/` so no reimport):
  `unity command script run --file AgentScripts/X.cs --entry X.Method`.
- One-liners: `unity command script eval "return ...;"`.
- If a command hangs, run `unity command editor status`. `blocked_by_dialog` means a human must
  dismiss the dialog.
- Exit code 2 means the command line is wrong; fix it. Exit code 6 means the command ran and failed;
  read the error, and don't resend it unchanged.
- Pipeline docs: `Library/PackageCache/com.unity.pipeline@*/Documentation~/`.

## Screenshots: engine rendering only

Capture visuals **only** through the engine's render capture. **Never** take desktop or OS screenshots.

```bash
unity command capture game_view  --output-path Screenshots/name.png   # Game view render target (incl. overlay UI in Play Mode)
unity command capture game_view  --source camera --camera Main\ Camera --output-path Screenshots/cam.png
unity command capture scene_view --output-path Screenshots/scene.png  # Scene camera render, no gizmos
```

`Screenshots/` is git-ignored.

## Building

The Editor normally has the project open, so build through it rather than with `unity build`, which
starts a second batch-mode Editor and conflicts with the open one. Use a `script run` entry point
that calls `BuildPipeline.BuildPlayer` with `BuildTarget.StandaloneWindows64`, and write the output
to `Builds/` (git-ignored). The open Editor's build session must be idle first. With the Editor
closed, `unity build` works for CI-style builds.

## Autonomous development workflow

1. Check that `unity status` is ready and the console is clean before starting.
2. Make small, focused changes. Edit C# on disk, recompile, and poll until compilation completes.
3. Get zero console errors, then run the relevant edit-mode and play-mode tests.
4. Check visual changes with an engine capture (see above), not a desktop screenshot.
5. Commit in logical units with clear messages. Push to `main` when a unit is complete and verified.
6. Keep this file current when environment, workflow or conventions change.

## Git conventions

- `.gitignore` excludes `Library/`, `Temp/`, `Obj/`, `Logs/`, `UserSettings/`, `Build(s)/`, IDE
  files, `AgentScripts/` and `Screenshots/`.
- `.gitattributes` keeps Unity YAML as text (merge driver `unityyamlmerge`) and routes binaries
  (textures, models, audio, video, fonts, DLLs, archives, LightingData) to **Git LFS**. Add new
  binary types there before committing them.
- Optional: register UnityYAMLMerge locally to get smart merges:
  `git config merge.unityyamlmerge.driver '"<Editor>/Data/Tools/UnityYAMLMerge.exe" merge -p %O %A %B %A'`.
