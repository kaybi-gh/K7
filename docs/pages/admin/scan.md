# Understand a scan

What K7 does with a new file, when you can play it, and why the rest comes later.

## From the file to the title

![Scan, probe, creation, enrichment, polish: a file is found, then playable, visible, complete and comfortable to watch](../drawings/scan-{lang}.svg)

The steps overlap: K7 reads the first files while the scan is still going through the folder. That is why a large library fills up little by little.

A later scan only handles what is new or changed.

## When can I play it?

**As soon as the file has been read**, before its poster arrives. Reading takes little time: K7 looks at the description of the file, not at the whole video.

A title usually becomes visible once it is playable. If you open one too early, K7 says that it is being prepared and handles it first. The page updates by itself.

> [!NOTE]
> Just after a scan, a video that only needs a new container may be transcoded. K7 has not yet located the points where it can be cut. This passes once the preparation is done.

## What happens afterwards

None of this work prevents playback:

- **Preparation**: K7 locates the points where the video can be cut, to send it without transcoding to a device that does not accept its container.
- **Openings and credits**: K7 compares the sound of the episodes of a season. The theme song of the series is taken from the opening found.
- **Thumbnails** of the progress bar.
- **Other pictures**: backgrounds, portraits, and smaller copies of each picture.
- **Subtitles** and **lyrics**, when you turned on their processing at scan.
- **Sound of the music**, for its waveform and its volume.

Most of them can be turned off for each library: see [Add your media](libraries.md#go-further).

## Why in this order

- **Reading before showing.** Otherwise, you would see titles that cannot be played.
- **Posters before thumbnails.** A library is easier to browse with posters. Thumbnails only serve during playback.
- **Long work last.** Finding openings or making thumbnails means going through whole videos. Placed first, this work would hold back everything else for hours.

The order is fixed. If the most urgent work is waiting for an online database, K7 moves on to something else in the meantime.

## The execution lanes

Each lane gathers the tasks that use the same resource: the disk, the processor or an online database. A limit keeps them from slowing each other down.

| Lane | What it does | Limit at first |
|---|---|---|
| **Library scan** | Lists the files of a folder | 1 |
| **Container probe** | Makes files playable | 4 |
| **Metadata** | Creates the titles, looks for texts and pictures | 8 |
| **Ffmpeg preparation** | Prepares the videos, extracts subtitles | 1 |
| **Media analysis** | Openings, theme songs, sound of the music | 1 |
| **Image extraction** | Thumbnails, pictures taken from a video | 1 |
| **Image processing** | Smaller copies of the pictures | 2 |
| **Federation** | Exchanges with linked servers | 1 |
| **Offline downloads** | Converts the videos to download | 1 |

**Worker count** sets how many tasks run at once, all lanes together: 3 at first.

## Adjust during a large import

::: where
Administration > Health > Background tasks
:::

Open the settings of the page.

- **The server is struggling, or playback stutters**: set **Media analysis** and **Image extraction** to `0`. Titles keep arriving. Put the limits back afterwards: the tasks have waited. Keep **Ffmpeg preparation** running, it avoids transcoding.
- **The machine has power to spare**: raise **Worker count** little by little.
- **Posters are slow to arrive**: the online databases limit the requests. Raising the limits changes little.

> [!WARNING]
> At `0`, **Container probe** leaves new files unplayable, and **Metadata** prevents new titles from appearing.

A task failed, or a title is still incomplete? See [Keep the server healthy](maintenance.md).
