# ProjectW HybridCLR development patch workflow

This PoC keeps the Unity/Android integration in the base APK and loads gameplay code from a
HybridCLR assembly. Devices check for an update only when the app starts.

## Runtime layout

- `ProjectW.Bootstrap`: fixed in the APK; downloads, verifies, promotes, and rolls back patches.
- `ProjectW.Contracts`: fixed in the APK; the minimal contract between the bootstrap and gameplay.
- `ProjectW.HotUpdate`: downloaded gameplay assembly.
- `PatchChannels/dev.json`: stable public pointer to the active GitHub Release manifest.

The device stores patch slots below `Application.persistentDataPath/patches`:

- `current`: active patch.
- `previous`: rollback patch.
- `staging`: incomplete download that is never executed.
- `boot-pending`: removed only after hot-update startup reports success.

If the previous app run stopped before reporting success, the next launch restores `previous`.
If the network or verification fails, the last valid patch or the APK-embedded assembly starts.

## One-time/base APK workflow

Use Unity `6000.3.8f1` with Android Build Support and its SDK/NDK installed.

From the Unity menu:

1. Run `ProjectW > Hot Update > 1. Configure HybridCLR`.
2. Run `ProjectW > Hot Update > 2. Install HybridCLR Runtime` after a fresh clone or package update.
3. Run `ProjectW > Hot Update > 4. Build Base APK`.
4. Install `APK/ProjectW-HybridCLR.apk` on the remote device.

The base build runs HybridCLR `Generate/All`, embeds a fallback hot-update DLL and AOT metadata,
and produces a development APK. Rebuild/reinstall it when Bootstrap, Contracts, Unity packages,
native plugins, Android settings, Unity, or HybridCLR change.

### Current base APK

- Base version: `28`
- Artifact: `APK/ProjectW-HybridCLR.apk`
- Size: `53,327,326` bytes (`50.86 MiB`)
- SHA-256: `e8679a472118874f5148deac33f9d365c69c8eaac5ea85ea0c2e50775fa115f4`
- Required for: the StudioUI UI Toolkit title and operations workspace, the reviewed interaction
  and motion system (including focus and reduced motion), the unified remote Addressables
  catalog/content pipeline, all fixed Bootstrap operations, centered floating popups with full-header
  drag feedback, fixed close actions, border/corner resizing, retained manual Gantt scroll position,
  layered remote crew portraits using `StyleBackground(Texture2D)`, and deterministic runtime tint
  for neutral-white rear/front hair layers using `IStyle.unityBackgroundImageTintColor`, plus the
  code-drawn three-frame boiling-line treatment on major workspace boundaries and section panels,
  plus the patchable remote StudioUI shell and its APK fallback.

Base APK v28 adds the company-management campaign save/metadata shapes and the hall-of-fame
text-field surface. The APK was built from source `197c0e2`; the subsequent saved-opportunity
restore correction (`cb12617`) is delivered in the matching HotUpdate patch. The APK archive and
embedded HotUpdate/AOT files were verified locally. Device smoke testing remains pending.

Base APK v27 retains the v26 remote StudioUI flow and adds a paper-toned fixed loading panel while
the channel, manifest, and immutable patch files are checked and verified. This panel necessarily
lives in Bootstrap because HotUpdate has not started yet.

Base APK v26 introduced loading `ui/studio/root` from the active patch's staged Addressables catalog before UI
binding. After Addressables initialization, it clears the APK default resource locators so the
active patch catalog owns duplicate addresses. If the catalog or remote UI is unavailable, it uses
the frozen `Resources/StudioUI` fallback. Install this APK once; subsequent UXML, USS, PNG,
portrait, and reviewed UI-animation
changes are delivered through patches instead of APK rebuilds.

## Routine code patch workflow

### Local automatic development deployment

Commit the intended source files on `ai-integration` and trigger the local PowerShell runner:

```powershell
.\tools\Deploy-Dev.ps1 -PlanOnly
.\tools\Deploy-Dev.ps1 -AotReviewed
```

The second command starts a detached process and returns its PID and log path immediately.
The process pushes the committed source, chooses the build from changes since the deployed
APK/patch, builds and publishes the required artifacts, and commits/pushes the channel or APK.
Documentation-only changes are pushed without a Unity build. APK builds also publish a matching
patch. Increment `PatchBootstrapper.BaseVersion` for fixed-layer source changes before triggering.

- `-Mode Auto` (default), `Patch`, `Apk`, or `None` selects automatic or explicit deployment.
- `-Verification Quick` (default) checks build success, local artifact integrity, and the public
  patch manifest. `Full` additionally runs EditMode tests and downloads each public patch file
  to verify size and SHA-256.
- `-TestFilter` runs a selected EditMode test fixture before the build, including in Quick mode.
- `-AotReviewed` confirms the code/content AOT audit for patch-only deployment. It is required
  for patches and does not substitute for the actual audit.
- `-PlanOnly` reports the deployment classification without starting a build or pushing.
- Logs are in `Logs/Deploy-*.log`. A failed stage stops the remaining deployment. Retry with
  a new trigger after inspecting the logs. The runner allocates a fresh immutable patch version.

Keep the Unity project and committed source stable while the background runner is active.
The runner serializes deployments within the checkout and rejects tracked source changes.
Development sessions can end immediately after triggering it. The runner owns the subsequent
build-generated APK and channel commits and pushes, so no CI minutes or ongoing LLM session are
required. The device receives a patch on next launch; an APK update requires installing the new APK.

### Manual patch workflow

Keep gameplay changes inside the `ProjectW.HotUpdate` assembly. The local credential wrapper
`tools/Publish-DevPatch.local.ps1` is ignored by Git. Put the fine-grained token in its
`$githubToken` value once, then the LLM can build and publish the next patch with:

```powershell
.\tools\Publish-DevPatch.local.ps1
```

The wrapper derives the next date/sequence version from `PatchChannels/dev.json`. An explicit
version remains available with `-Version 20260721-002`. The token needs `Contents: write` only for
`BaekNothing/ProjectW`.
It stays on the development PC and is never stored in the APK or repository.

The script:

1. Compiles the Android hot-update assembly.
2. Creates `PatchBuild/dev-YYYYMMDD-NNN` with DLL, data, available AOT metadata, the remote
   Addressables catalog/bundles, hashes, and one unified manifest.
3. Creates a public prerelease such as `dev-20260721-001` and uploads its assets.
4. Updates the local `PatchChannels/dev.json` pointer.

Review, commit, and push `PatchChannels/dev.json` to activate the release:

```powershell
git add PatchChannels/dev.json
git commit -m "Activate development patch dev-20260721-001"
git push
```

On its next launch, the device fetches the channel pointer from the public `ai-integration` branch,
downloads the immutable Release assets into `staging`, verifies size and SHA-256, and promotes the
patch. This development workflow does not require merging into `main`.

## Rollback

To roll all devices back, edit `PatchChannels/dev.json` so `manifestUrl` references an older valid
release, then commit and push that single file. Patch versions are monotonic on-device, so a normal
lower version is ignored. For an intentional rollback, publish the older known-good contents again
under a new, higher `dev-YYYYMMDD-NNN` version and point the channel to it.

Do not overwrite assets in an existing release. Every manifest uses tag-specific immutable URLs so
a device cannot combine files from two releases.

## Unified remote-content boundary

Code, data, and reviewed Addressables content are published through the same immutable
`dev-YYYYMMDD-NNN` GitHub Release and `patch-manifest.json`. The bootstrap downloads and verifies the
catalog, hash, and bundles in the same staging slot as the HotUpdate DLL, then promotes or rolls back
the complete release atomically. The authoritative live UI shell is
`Assets/MilestonePrototype/RemoteAssets/UI/StudioUI`; its UXML, USS dependencies, and UI textures
are packed into `ProjectW Remote UI`. `Resources/StudioUI` is a base-only recovery fallback and is
not the routine style-editing target after v26. New asset types still require an AOT review of their
typed load path.

## AOT compatibility warning

The downloaded assembly can replace managed gameplay logic, but it cannot assume that arbitrary
Unity, package, platform, native, or generic AOT implementations exist in the installed APK.
Supplemental AOT metadata does not add missing native implementations.

Before publishing a patch, audit every newly referenced external member and exact overload against
the installed base APK. Editor compilation and tests are not sufficient evidence. Follow
`Assets/Specification/Operation/HotUpdateAotSafety.md`.

If the normal implementation needs an unproven AOT member, do not hide it behind reflection or a
distorted workaround. Tell the user, reclassify the change as base-APK-affecting, preserve the
required surface explicitly, and build a new APK.
