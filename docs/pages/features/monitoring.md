# Server health

The administration shows the activity of the server, the anomalies of the library and the background tasks.

![The diagnostics page](../../../site/src/captures/diagnostics-{lang}.jpg)

## Dashboard

It shows in real time the accounts online, the current streams, the processor and the memory of the machine with the part of K7, and the bandwidth of the streams. For each disk, a bar gives the share of each library, of the files of K7 and of the free space. Each stream gives the account, the device, the playback mode and the reason for transcoding.

## Diagnostics

A bar gives the share of titles in order. Anomalies are in two groups: those that wait for the administrator, and those K7 repairs when asked.

| Anomaly | Repair |
|---|---|
| Missing poster, texts or cast, identifier not found | New search at the providers |
| File not analyzed, missing thumbnails, chapters, theme song, openings or sound analysis | New processing of the file |
| File without a title | New attempt to create the title |
| Duplicates | Merge, all at once or into the entry you choose |
| Name of a file not recognized | By hand |
| Album to check | Decision of the administrator |
| Title without a file, folder unavailable | Outside K7: files, disk or access rights |

The first four are repaired from K7, for one title or for all. A repair does not guarantee a result: a title may be missing from every provider.

## Background tasks

Tasks run in order of priority: making files playable, showing titles, then thumbnails and openings. The number of simultaneous tasks can be set, and each kind can be paused.

A failed task is tried again, with a longer delay each time. When a provider limits requests, K7 waits for the delay it indicates.

| Task | Kept in the list |
|---|---|
| Finished | 7 days |
| Failed | 30 days |

## Data available

- **History**: playbacks of every account, guests included.
- **Statistics**: hours, titles, devices, resolutions, reasons for transcoding.
- **Devices**: apps used, and those older than the server.
- **Reports**: technical reports sent by the devices.

## Limits

- K7 has no built-in backup. The database and the data folder are saved with external tools.
- A database can only be used by one K7 server at a time.
