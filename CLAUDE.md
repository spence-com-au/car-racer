# CLAUDE.md

A LAN-multiplayer arcade kart racer for Android, built with Unity 6.3 LTS and Netcode for GameObjects. Read
[`docs/design.md`](docs/design.md) before changing behaviour: it records the decisions already made (host-as-referee,
owner-authoritative cars, sphere physics, items, bots…) and the milestone plan. Update it in the same PR when a decision
changes.

## Pull requests

- **`master` is the default branch.** Branch from `origin/master` and open a PR; don't push to `master`.
- **Open PRs ready for review, not as drafts.** Claude reviews every non-draft PR into `master` on each push, from the
  org `Workflows` ruleset's `claude-review.yaml`. A draft gets no review, and the ruleset reviews one marked ready only
  on its next push.
- **Keep PRs small enough to review in full** — roughly under 1,500 changed lines and one concern each. The automated
  reviewer reads only part of a larger PR and won't approve it. Split big work into a series of PRs into `master`,
  opening each only once the one before has merged. Until then keep the next part on a branch of its own; once the one
  before is squash-merged, move it across with `git rebase --onto origin/master <base>`, where `<base>` is the earlier
  PR's commit it was built on, so its diff shows only its own change. A PR based on another branch gets no review or
  required checks, which cover only PRs into `master`, and a PR into `master` that still carries an open PR's commits
  merges them with its own.
- **A PR is not done when it is opened.** Watch it: fix failing checks, and address each review finding or reply with
  why not, then resolve the thread.
- **Leave merging to the user.** Open PRs with auto-merge off, don't ask about turning it on, and don't merge by hand:
  the user turns squash auto-merge on, as [`.claude/rules/org/pull-request.md`](.claude/rules/org/pull-request.md) says.
  It fires as soon as the rules in force on `master` are met; read them from
  `gh api repos/{owner}/{repo}/rules/branches/master` rather than assuming a given check or an open thread holds it
  back.

## Code layout

- **`Unity/Assets/CarRacer/Core`** — engine-independent logic (`noEngineReferences`). Anything that can be plain C# goes
  here: protocol, rules, scoring, track geometry, physics formulas, bot decisions. It must have `dotnet test` coverage
  in `dotnet/CarRacer.Core.Tests`.
- **`Unity/Assets/CarRacer/Game`** — thin Unity glue (MonoBehaviours, NGO, UI, platform code).
- **`Unity/Assets/CarRacer/Editor`** — player settings (`ProjectConfigurator`), build script, Android manifest
  post-processing. Player settings are applied from code, not hand-edited.
- Core uses its own `Vec3`/`Vec2`; convert with `UnityConversions`.
- C# 9 (Unity's compiler): no newer language features in `Core`, `Game` or `Editor`.

## Before pushing

```sh
dotnet test dotnet/CarRacer.sln          # core unit tests; need ffmpeg and ffprobe on PATH
python3 tools/generate_unity_meta.py     # create .meta files for any new Unity assets
python3 tools/generate_unity_meta.py --check

# linters (the Lint workflow runs the same)
dotnet format dotnet/CarRacer.sln --severity warn                   # C# style and naming, Core + tests
dotnet format whitespace --folder Unity/Assets/CarRacer             # C# layout, Game/Editor/Unity tests
ruff check --fix tools && ruff format tools                         # Python
git ls-files -z '*.md' | xargs -0 mdformat                          # Markdown
shellcheck server/*.sh
docker run --rm -v "$PWD:/repo" -w /repo rhysd/actionlint:1.7.7    # workflows
```

A cloud session starts without most of these tools. Install them outside the checkout, and `mdformat` as below:

```sh
curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0     # .NET 8 SDK, into ~/.dotnet
uv tool install shellcheck-py==0.10.0.1     # the version actionlint's image bundles; later ones add checks CI lacks
go install github.com/rhysd/actionlint/cmd/actionlint@v1.7.7     # run as `actionlint`, as there's no Docker daemon
export PATH="$HOME/.dotnet:$HOME/go/bin:$PATH"
```

- **C# style lives in `.editorconfig`**: Allman braces, braces always, `_camelCase` private fields, no unused usings.
  `dotnet format` and `ruff` fix what they can in place; CI runs them in check mode.
- **`mdformat` formats Markdown** to `.mdformat.toml`: each paragraph and list item filled to its `wrap` width and table
  columns padded. Install it with the Lint workflow's `Markdown` job's `pipx install` command, whose pinned versions and
  Python 3.13 keep local output the same as CI's. A cloud session has no `pipx`, and its `pip` can't install one: pass
  the same pins to `uv tool install --python 3.13`, each `--preinstall` as a `--with`.
- **Every file under `Unity/Assets` needs a `.meta` file.** Files written outside the editor get one from
  `tools/generate_unity_meta.py` (deterministic GUIDs); CI fails if any are missing.
- **Unity code can't be compiled outside CI here.** The `Build` workflow compiles it, runs the EditMode/PlayMode tests
  and builds a development APK on every PR that changes `Unity/`, `server/` or `build.yaml`; treat that check as the
  compile check for `Game`, `Editor` and Unity tests.
- **Bump `DiscoveryConstants.ProtocolVersion`** whenever any network message format changes, and replace the branch name
  commented at the end of its line with yours. Parallel PRs often take the same number, and the names make two such
  bumps conflict where identical lines would merge silently, leaving two incompatible builds on one version. On that
  conflict, take `master`'s number and go one past it. A new `EventRules` bit and a new `docs/design.md` §16 milestone
  number clash too: resolve it by renumbering yours, never by keeping both on one number.

## Builds and devices

- Development APKs are signed with the committed `Unity/Keystores/debug.keystore` so they install over each other;
  release APKs are signed with the keystore in GitHub secrets (`release.yaml`, on `v*` tags). Never sign a release with
  the debug key.
- Minimum Android 8.0 (API 26), ARM64. The Pixel 2 XL is the low-end performance baseline.

## Screenshots

A PR that changes what the game draws needs screenshots, as
[`.claude/rules/org/pull-request.md`](.claude/rules/org/pull-request.md) says. Unity can't build here, but the `Build`
workflow's `CarRacer-linux-server` artifact is the whole game for Linux, and it runs in a cloud session under Xvfb with
software GL. Take the before shots from `master`'s latest green `Build` run and the after shots from the branch's: real
frames, not mock-ups.

```sh
gh api -X POST 'repos/{owner}/{repo}/actions/workflows/build.yaml/dispatches' -f ref=<branch>  # a run by hand builds
gh run download <run-id> -R spence-com-au/car-racer -n CarRacer-linux-server -D <dir>  # once Server Build finishes
apt-get install -y xdotool
Xvfb :99 -screen 0 1280x720x24 &
(cd <dir> && HOME=<new empty dir> DISPLAY=:99 ./CarRacer -screen-width 1280 -screen-height 720 -screen-fullscreen 0 &)
DISPLAY=:99 xdotool search --sync --name 'Car Racer' windowfocus --sync   # unfocused, the game draws only black
DISPLAY=:99 import -window root shot.png
ffmpeg -f x11grab -video_size 1280x720 -i :99 -t 5 -pix_fmt yuv420p clip.mp4   # a clip; browsers can't play yuv444p
```

- **Clicks drive the menus.** A new `HOME` opens at the name prompt, where Return does nothing: click Continue
  (`xdotool mousemove 640 388 click 1` at 1280×720). Demo races bots with nobody driving, for cars on the move.
- **Have the after shots up before opening the PR.** The review asks for missing screenshots and then looks again only
  after the next push. If it already has, re-run its workflow run with
  `gh api -X POST 'repos/{owner}/{repo}/actions/runs/<id>/rerun'`, the id from the `Review` check's details URL;
  requesting `claude[bot]` as a reviewer does nothing.
- **A change to how cars move** that stills can't show can use a clip, or a chart from a `Core` simulation captioned as
  simulated.
