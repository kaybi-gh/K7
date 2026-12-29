# Keep the server healthy

See what is running, fix what is missing and give K7 the memory it needs.

## What is happening now

- **Dashboard**: streams, processor, memory, what fills each disk.
- **Activity > Playback History**: who played what, guests included.
- **Activity > Statistics**: what the server is used for, over a period.
- **Health > Background tasks**: what K7 is doing, and what waits.
- **Health > Diagnostics**: what is wrong with the media.
- **Health > Reports**: the reports sent by devices.

Who is watching, and why a video is converted, is in [See who is watching](activity.md).

## Fix the media

Open **Diagnostics**. The bar shows how many titles are fine. The issues come in two groups:

- **Needs your attention**: a drive to plug back, a title to identify, duplicates to settle.
- **K7 can do it by itself**: **Repair all** starts the repair of one kind of issue. It does not promise a result: a title may exist at no provider.

Click an issue to see its titles. Duplicates show together: **Keep this one** gathers the others on the entry you choose. For duplicates and albums, **Decide one by one** asks one question at a time.

An item you cannot or do not want to deal with: open its menu and choose **Ignore**. K7 no longer counts it and does not repair it. **Ignored**, at the bottom of the page, lists them, with **Restore**. **Ignore all** does the same for a whole issue.

The bottom of the page sums up each library. The **?** explains each issue.

![The diagnostics page](../../../site/src/captures/diagnostics-{lang}.jpg)

<details>
<summary>Unidentified files</summary>

K7 did not recognize the file. Re-identify it.

</details>

<details>
<summary>Titles not recognized</summary>

The title was found, but not at a provider.

</details>

<details>
<summary>Albums to confirm</summary>

K7 hesitates between several albums. Choose one.

</details>

<details>
<summary>Duplicates</summary>

Several entries for the same title. Choose the one to keep: files, plays and reviews go to it. If they are two different titles, re-identify the wrong one.

A movie can also be an episode of a series, as anime movies often are. Both play. Keep both, delete one, or gather the files in one place.

</details>

<details>
<summary>Missing chapters, theme songs, openings</summary>

Comfort only. Playback works.

</details>

<details>
<summary>Every issue K7 looks for</summary>

**Files**

- **Folders that cannot be read**: K7 no longer reaches the folder. Check the mount and the rights, it cannot repair this.
- **Unidentified files**: the file belongs to no title.
- **Files not analyzed**: the file was not read yet, so it cannot play.
- **Missing files**: the title is there, but its file is gone.
- **Missing HLS segments**: a computation that makes some videos start faster.

**Titles**

- **Missing pictures**, **Missing metadata**: a poster or genres are absent.
- **Old metadata**: the last update is too old.
- **Titles not recognized**: the title is linked to no provider.
- **Duplicates**, **Possible duplicates**: two entries for the same thing. K7 keeps the most complete one and moves the progress to it.

**Music**

- **Album identification to review**: for you to decide, album by album.
- **Missing members**: a band without its members.
- **Missing audio analysis**: K7 has not listened to the track yet. No waveform, no adjusted fades or volume.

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

**Dashboard > Disk space** shows, for each disk, what your libraries and the files of K7 take, and what is left. **Other files** are everything K7 does not manage. The free space turns orange under 20%, then red under 10%.

K7 counts its own files once a day. The round arrow counts them again now.

The conversion folder, `/data/transcoding`, can be emptied without risk. Its maximum size is in **Transcoding**.

## If a folder disappears

When a disk is not mounted, K7 keeps the titles and warns in the logs. It never treats an empty folder as a deletion. To really remove everything, delete the library.
