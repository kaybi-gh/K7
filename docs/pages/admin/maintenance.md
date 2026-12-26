# Keep the server healthy

See what is running, fix what is missing and give K7 the memory it needs.

## What is happening now

- **Dashboard**: streams, processor, memory, free disk space.
- **Activity > Playback History**: who played what, guests included.
- **Activity > Statistics**: what the server is used for, over a period.
- **Health > Background tasks**: what K7 is doing, and what waits.
- **Health > Diagnostics**: what is wrong with the media.
- **Health > Reports**: the reports sent by devices.

Who is watching, and why a video is converted, is in [See who is watching](activity.md).

## Fix the media

Open **Diagnostics**. Each issue has a level: error, warning or information. **Fix all** starts the repair of one kind of issue. It does not promise a result: a title may exist at no provider.

![The diagnostics page](../../../site/src/captures/diagnostics-{lang}.jpg)

<details>
<summary>Unlinked file</summary>

K7 did not recognize the file. Re-identify it.

</details>

<details>
<summary>Missing external id</summary>

The title was found, but not at a provider.

</details>

<details>
<summary>Album identification to review</summary>

K7 hesitates between several albums. Choose one.

</details>

<details>
<summary>Duplicates</summary>

Two entries for the same title. K7 can merge them.

</details>

<details>
<summary>Missing chapters, theme songs, openings</summary>

Comfort only. Playback works.

</details>

<details>
<summary>Every issue K7 looks for</summary>

**Files**

- **Inaccessible path**: K7 no longer reaches the folder. Check the mount and the rights, it cannot repair this.
- **Unlinked file**, **Unidentified files**: the file belongs to no title.
- **Missing file metadata**: the file was not read yet, so it cannot play.
- **Missing files**: the title is there, but its file is gone.
- **Missing HLS segments**: a computation that makes some videos start faster.

**Titles**

- **Missing pictures**, **Missing metadata**: a poster or genres are absent.
- **Stale metadata**: the last update is too old.
- **Missing external ID**: the title is linked to no provider.
- **Duplicate**, **Suspected duplicate**: two entries for the same thing. K7 keeps the most complete one and moves the progress to it.

**Music**

- **Album identification to review**: for you to decide, album by album.
- **Missing members**: a band without its members.
- **Missing audio analysis**: AudioMuse has not listened to the track yet.

**Comfort**

- **Chapters not extracted**, **Theme song not generated**, **Intro/outro missing**.

</details>

## Background tasks

K7 does the most useful work first: making files playable, then showing them, then the rest. [Understand a scan](scan.md) explains this order, the execution lanes, and how to relieve the machine during a large import.

When an online database asks to wait, the page shows until when it is paused.

<details>
<summary>A task failed</summary>

K7 tries again by itself, waiting a little longer each time. Open the task to read the error, cancel it or delete it. Finished tasks stay 7 days in the list, failed ones 30 days.

</details>

## Memory

K7 keeps memory after a big scan. This is normal. Set a limit in `docker-compose.yaml`:

```yaml
k7-server:
  mem_limit: 2g
```

| Server | Limit |
|---|---|
| Small library, a trial | `1g` |
| A home, one or two streams | `2g` |
| Large library, several people | `3g` to `4g` |

Add about 1 GB for each video converted at the same time by the processor. A graphics card needs far less. Postgres uses 256 to 512 MB of its own.

## Disk

The conversion folder, `/data/transcoding`, can be emptied without risk. Its maximum size is in **Transcoding**.

## If a folder disappears

When a disk is not mounted, K7 keeps the titles and warns in the logs. It never treats an empty folder as a deletion. To really remove everything, delete the library.
