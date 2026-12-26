# Hardware transcoding

Let your graphics card convert videos, so that the processor stays free.

::: where
Administration > Transcoding
:::

## Do you need it?

Most of the time K7 sends the file as it is, and nothing is converted. It converts the video only when the device cannot play the format, or when someone picks a lower quality.

Without a graphics card, the processor does the work. That is fine for one stream now and then. It becomes slow with several streams, or with 4K.

## Turn it on

Add the lines for your card to the `k7-server` service in `docker-compose.yaml`.

:::: tabs

::: tab Intel or AMD

```yaml
devices:
  - /dev/dri:/dev/dri
```

This opens the card to K7 through VAAPI. The drivers are already in the K7 image.

:::

::: tab NVIDIA

Install the NVIDIA Container Toolkit on the machine first, then add:

```yaml
gpus: all
environment:
  NVIDIA_VISIBLE_DEVICES: all
  NVIDIA_DRIVER_CAPABILITIES: compute,utility,video
```

`video` is required. Without it, the card is visible but cannot encode.

:::

::: tab No card

Nothing to add. K7 uses the processor, and **Encoder mode** can stay on **Auto**.

:::

::::

Then recreate the container. K7 looks for cards only when it starts.

```bash
docker compose up -d --force-recreate k7-server
```

## Check that it works

Open **Administration > Transcoding**. **Detected hardware encoders** lists only the encoders that passed a real test. Choose **Test encoder** to run one yourself.

![The Transcoding page with the encoder mode and the encoders found](../../../site/src/captures/transcoding-{lang}.jpg "The encoders found are at the bottom of the page.")

| In the list | Your card |
|---|---|
| `h264_vaapi`, `hevc_vaapi` | Intel or AMD |
| `h264_qsv`, `hevc_qsv` | Intel Quick Sync |
| `h264_nvenc`, `hevc_nvenc` | NVIDIA |

## Limit the work

- **HDR to SDR tonemapping**: keeps correct colors when an HDR video goes to a screen without HDR.
- **Max concurrent transcodes**: how many conversions run together. `0` means no limit.
- **Temp storage quota (MB)**: size of the conversion folder. `0` means no limit.
- **Encoder lookahead segments**: how far ahead K7 converts. Higher is smoother, with more work at once.

## Turn conversion off

You can avoid any conversion of the picture, for example on a small machine:

- for a library, with the **Transcoding** option in its settings,
- for a person, with the right to transcode in [their account](accounts.md).

One of the two being off is enough. Videos then play in original quality only, and those the device cannot read show a message. The sound is still converted when needed.

A change applies in less than a minute. A public link only follows the library setting.

## If it does not work

<details>
<summary>No encoder is detected with an Intel or AMD card</summary>

1. Check that `/dev/dri` exists on the machine: `ls /dev/dri` must show a `renderD` file.
2. Run `docker compose exec k7-server vainfo`. An error here means the driver does not reach the container.
3. If the error is about permissions, add the `video` and `render` groups of the machine with `group_add`.

</details>

<details>
<summary>The test says "Cannot load libcuda.so.1"</summary>

The container does not see the NVIDIA card. Mounting `/dev/dri` is not enough for NVIDIA: use the lines of the **NVIDIA** tab, and check that the Container Toolkit is installed.

</details>

<details>
<summary>Playback stays stuck</summary>

Set **Encoder mode** to **Software only** while you look for the cause. Videos play again, with the processor.

</details>

When K7 converts a video, and when it does not, is explained in [Video playback](../features/playback.md#playback-modes).
