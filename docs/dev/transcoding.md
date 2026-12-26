# Transcoding

How the server chooses an encoder and a quality, and what it accepts from the hardware.

![Direct when the device reads the file as it is, Transmux when it reads the picture, Transcode otherwise](drawings/playback-decision.svg)

The decision is made in `GetStreamUri`, for each playback.

K7 uses **ffmpeg** for on-the-fly transcoding and HLS when the client or network cannot play the original.

| Deploy | ffmpeg |
|---|---|
| Official Docker image | Installed in the image (`PATH`) |
| Custom / local run | Install ffmpeg/ffprobe, or set `Paths:FFMpegBinaryFolder` |

| Setting | Role |
|---|---|
| `Paths:FFMpegBinaryFolder` | Optional directory override |
| `Paths:Transcoding` | Working directory for segments / temp files |

Size the transcoding volume for concurrent streams. Safe to wipe between runs (cache). Idle jobs are removed after about 1 hour.

## Hardware acceleration

The server probes ffmpeg once per process lifetime (in-memory cache), then **verifies** each candidate hardware encoder with a short encode test. Only encoders that actually work are listed under Admin -> Transcoding. Built-in ffmpeg encoder names (for example `h264_nvenc` on Ubuntu packages) are **not** enough - the GPU device and drivers must be reachable inside the container. Failed probes (for example NVENC without a GPU) are summarized once at Information without dumping full ffmpeg stderr. Details stay at Debug.

NVENC verification encodes a few lavfi frames from system memory. It does **not** require the `scale_cuda` filter (often missing from distro ffmpeg) or an explicit CUDA device init. If `scale_cuda` and the `cuda` hwaccel are both present, transcode keeps decode/scale on the GPU. Otherwise NVENC still encodes, with scale on the CPU.

Supported families:

- NVIDIA: `h264_nvenc`, `hevc_nvenc`
- Intel Quick Sync: `h264_qsv`, `hevc_qsv`
- VAAPI (Intel/AMD via `/dev/dri`): `h264_vaapi`, `hevc_vaapi`
- Also: VideoToolbox, AMF
- Software fallback: `libx264` / `libx265`

Controlled in **Admin -> Transcoding** (server setting `TranscodeSettings`), not `appsettings.json`:

- Hardware encoder mode: Auto / Software / HardwarePreferred
- HDR tonemap and concurrency / quota options
- APIs: `/api/admin/transcode/settings`, `/capabilities`, `/test`

Use **Test encoder** after changing Compose devices. If verification finds no working hardware encoder, Auto falls back to software.

### Docker Compose device passthrough

The stock [`docker-compose.yaml`](../../docker-compose.yaml) does **not** pass through GPUs. Add one of the following to the `k7-server` service, then recreate the container and confirm Admin -> Transcoding.

**Intel / AMD (VAAPI)** - mount DRM render nodes:

```yaml
devices:
  - /dev/dri:/dev/dri
```

Rebuild/pull an image that includes VAAPI drivers (`va-driver-all`, plus Intel non-free when available on amd64). The stock K7 image installs these; older builds with only `ffmpeg` will not encode even with `/dev/dri` mounted.

The entrypoint adds `appuser` to the GIDs that own `/dev/dri/renderD*` / `card*` so you usually do **not** need Compose `group_add`. If encode probes still fail with permission errors, add the host `video` / `render` GIDs explicitly:

```yaml
# group_add:
#   - "44"    # video (example - check `getent group video` on the host)
#   - "992"   # render (example - check `getent group render` on the host)
```

`/dev/dri` does **not** enable NVIDIA NVENC. It only exposes Intel/AMD DRM devices for VAAPI (and often QSV on Intel).

K7 initializes VAAPI with `-init_hw_device vaapi=va:/dev/dri/renderD*` before the input, then `format=nv12,hwupload` + `h264_vaapi` / `hevc_vaapi`. If Admin still shows no hardware encoders after mounting `/dev/dri`, check container logs for `Hardware encoder probe complete` / Debug verification lines and run `vainfo` inside the container.

The web player (public share links included) and the Android app draw embedded PGS (Blu-ray image) subtitles themselves: the server sends the track as-is and does not transcode the video for it, so a file that only needed an audio conversion keeps its original video. Burn-in still applies to the Windows, Linux and Apple apps, federated libraries, and DVD / DVB image subtitles. A device registered before this version keeps burn-in until its app or browser tab has been reopened once.

PGS subtitle burn-in still does the overlay on the CPU (`scale2ref` / `overlay`). When VAAPI (or another encoder that sets a post-overlay `-vf`) is selected, K7 appends that filter inside the same `-filter_complex` (for VAAPI: `format=nv12,hwupload`) so encode can stay on the GPU. Decode stays software for burn-in so the overlay filters keep system-memory frames.

**NVIDIA (NVENC)** - NVIDIA Container Toolkit on the host, then:

```yaml
gpus: all
environment:
  NVIDIA_VISIBLE_DEVICES: all
  NVIDIA_DRIVER_CAPABILITIES: compute,utility,video
# or, Compose deploy form:
# deploy:
#   resources:
#     reservations:
#       devices:
#         - driver: nvidia
#           count: 1
#           capabilities: [gpu]
```

`NVIDIA_DRIVER_CAPABILITIES` must include `video`. Without it the toolkit does not inject `libnvidia-encode` and NVENC probes fail even when `gpus: all` is set.

After recreate: open Admin -> Transcoding, confirm detected hardware encoders lists only working encoders, and run **Test encoder**. Recreate the container (or restart the Aspire/local process) so the in-memory probe runs again.

Users pick stream quality in the player; that drives whether a remux/transcode session is needed.

## When encoding is not allowed

`IVideoTranscodingPolicy` combines `Library.TranscodingEnabled` and the `CanTranscode` capability of the current user. When one is off, the picture is never re-encoded. Direct Play, transmuxing and audio conversion stay available.

- Checked when the session is negotiated, for the HLS manifest and for each encoded segment. Answers are cached for 30 seconds.
- A video that needs an encode is refused with `415` (`VideoTranscodingDisabledException`). A burned-in subtitle is dropped when the video plays without it. When only the HLS segments are missing, the answer is "not ready", as for a new file.
- `IndexedFileStreamUri.VideoTranscodingAllowed` tells the player to offer only the original quality.
- Guest and share visitor accounts hold the capability by default.
- Linked servers: the requester applies its own user's capability and sends `VideoTranscodingAllowed` to the source. The library setting of the source applies when the source encodes (Origin execution).
