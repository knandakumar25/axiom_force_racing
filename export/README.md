# Unity exports

Run an export only after the owner names a target. Exports never run from GitHub Actions or as part of tests.

**Status: not verified.** No export has been run with this setup. The image tag was moved to the project's Editor version (6000.6.12f1) on 2026-12-08 without pulling it, so check that the tag exists before the first export.

## How the exporter works

The opt-in Compose `export` service runs [export.sh](export.sh) inside a GameCI Editor image (`unityci/editor`).

```powershell
docker compose run --rm export help
docker compose run --rm export <linux|windows|web|android>
```

- It needs a Unity licence file in `unity-license/` (local only, never committed or opened by agents).
- It calls `DriftCircuit.Editor.BuildScript.PerformBuild` and writes to `Builds/<target>/`.
- Set `GAMECI_IMAGE_TAG` to use another image. The default is the Linux IL2CPP image; other targets need the matching GameCI module image.
- macOS and iOS are refused: signing needs a native Mac workflow, which needs its own approval.

Before an Android or iOS export, run the app-store compliance check.

## Alternative: Unity's official headless image

[`../unity/Dockerfile`](../unity/Dockerfile) is a draft that installs an Editor with Unity's CLI. No Compose service uses it. It defaults to Editor 6000.7.0f1, which is newer than the project, and needs a floating licence server. See [Unity's requirements](https://docs.unity.com/en-us/engine/6000.7/manual/building-and-publishing/docker/requirements-reference).
