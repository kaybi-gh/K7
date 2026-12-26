# Transcoding

Transcoding converts a video during playback, when the device cannot read the original file.

![Two active streams: one sent as it is, one converted](../../../site/src/captures/streams-{lang}.jpg)

## Processing modes

| Mode | Picture | Sound, container | Load |
|---|---|---|---|
| **Direct** | Original | Original | Low |
| **Transmux** | Original | Converted if needed | Low |
| **Transcode** | Converted | Converted if needed | High |

The mode is chosen for each playback, from the formats the device declares.

## Reasons for converting the picture

- Format not supported by the device, or resolution too high.
- Lower quality requested in the player or in the settings.
- Image subtitles the device cannot show: they are burned into the picture.

When an HDR video is converted for a screen without HDR, its colors can be adapted.

## Encoders

| Hardware | Technology |
|---|---|
| Intel | VAAPI, Quick Sync |
| AMD | VAAPI |
| NVIDIA | NVENC |
| Without a graphics card | Processor |

The output formats are H.264 and HEVC. The encoders are tested when the server starts. Only those that work are offered.

## Limits set by the administrator

- Number of simultaneous conversions.
- Disk space used.
- Advance on the playback.
- Right to transcode of each account, and setting of each library.

Without permission, videos play in original quality only. The sound can still be converted.

## With a linked server

The server that owns the file decides which of the two converts it. By default, it is the server of the person who watches. See [Linked servers](federation.md).

## Limits

- Without a graphics card, converting a 4K video, or several videos at once, is slow on most machines.
- When the device cannot read the original and transcoding is not allowed, an error message replaces playback.
- A public link only follows the setting of the library.
