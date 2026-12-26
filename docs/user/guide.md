# Using K7

Guide for people using a K7 server that someone else (or you) already installed. Administrators: see [Install & run](../admin/install.md).

## Getting started

### Get an account

How you sign in depends on how the administrator configured the server:

| Mode | What you do |
|---|---|
| Admin-created local account | Username and password on the sign-in page (email optional) |
| Self-registration | Sign-up page when the admin enabled it (**disabled by default**): username required, email optional |
| OIDC / SSO | Provider button or automatic redirect when SSO is enabled (**disabled by default**) |
| Guest | Welcome screen -> continue as guest when Guest is active (Admin -> Users; **inactive until enabled**). On a TV app, if Guest is off, the device-link QR opens directly instead of welcome. |

Login uses your **username**. If you also set an email, you can sign in with that email as a convenience. Changing email later does not rename your username.

### Link OIDC to a local account (web)

If the server has OIDC enabled and your local account is not already linked:

1. Sign in with username/password.
2. Open **Settings -> Account**.
3. Under login methods, choose **Link ...** (provider display name).

Outcomes:

| Result | What you see |
|---|---|
| Linked | Success message |
| Already linked to this account | Info message |
| Already linked to another account | Dialog asking you to contact an administrator (no automatic merge) |

OIDC sign-in never attaches itself to an existing local account by email. Linking is always an explicit action from Settings (web client). Native apps do not offer this link button yet.

### Add a local password to an OIDC account

If you signed in with OIDC and the server also allows username/password sign-in, open **Settings -> Account** and choose **Set a password**. The live complexity rules are shown under the password field (defaults: at least 10 characters, uppercase, lowercase, a digit, and 4 distinct characters). If username/password sign-in is disabled (OIDC-only), the page explains that an administrator must enable it first.

Guest mode is limited: many Settings sections and personal features (My Space, offline, continue watching, personal history, and similar) are hidden. Playback sessions are still recorded so administrators can see Guest consumption under Admin -> Playback history.

### Two-factor authentication (2FA)

For password accounts, under **Settings -> Account**: enable 2FA, scan the QR code (or enter the shared key), confirm with a code, and store the recovery codes. You can regenerate codes or disable 2FA on the same page. At sign-in you enter an authenticator code (optional "remember this machine").

**Settings -> Account -> Sessions** lists the devices signed in on your account. Sign out one device, or sign out every other session and keep this one. An administrator can close every session of an account from Admin -> Users. A device that signed in before per-device sessions is fully closed only by signing out every session. App passwords under Settings -> Integrations -> External clients stay valid. Five wrong passwords lock sign-in for 15 minutes. An administrator unlocks the account from Admin -> Users. An open session is not dropped by the lock itself.

### After sign-in

1. Choose a profile on the **profile selection** screen if prompted (your user and any shared profiles pinned on this device). On native apps, **I am the only user on this device** opens that profile on the next launch after you have unlocked it once (PIN still applies until then). An expired session shows a dimmed card with an X. Pick another profile, tap **Add user**, or tap the expired card again to open the device-link QR (TV) or browser sign-in. The QR refreshes when its timer ends. From the QR screen, **Choose a user** returns to the picker when profiles are already on the device.
2. Browse from Home, or open **My Space** for playlists, history, and more.
3. Tune playback and privacy under **Settings**.

### Signing in someone else's account on a device (guardians)

An administrator can make you the guardian of an account, for example a child who has no phone to scan the TV code. You then link a device for that account from your own phone:

1. On the device (TV), open the device-link QR as usual.
2. Scan it with your phone, signed in with **your own** account.
3. Under **Who is this session for?**, pick the account instead of **Me**. The choice only appears when you are a guardian of at least one account.
4. If that account has a PIN, enter it. A wrong PIN keeps the code and the chosen account so you can try again.
5. Tap **Authorize Device**. The device is signed in as that account, exactly as if its owner had scanned the code.

You never need the password of the account, and your own session on the phone does not change. Only an administrator can add or remove guardians.

## Clients

Same interface in the browser and in native apps.

| Platform | Notes |
|---|---|
| Web | Open the server URL in a browser - no separate install |
| Android (phone) | Native app, also supports **Android Auto** (browse Home / Library / Playlists / Downloads, play radios from Home with the same names as in the app). Now playing has shuffle, repeat, and a 0-5 star rating (full stars only, same scale as in the app). You can open K7 from the car without launching it on the phone first. It restores the last unlocked profile. If the network drops on the road, music resumes where it stopped once the server is reachable again (K7 retries for 10 minutes). |
| Android TV | Native app for TV remotes, including Fire TV Stick (same Android APK). Prefer the app over the Fire TV Silk browser. Admin pages use a lighter layout (numbers instead of live charts, and background tasks refresh more slowly). Active streams stay live. |
| Windows | Native app |
| Linux | Native app (GTK4). Flatpak, Debian / Ubuntu package, or tarball from GitHub Releases. Video playback is included (no separate VLC install) |
| iOS | Sideload IPA from GitHub Releases (AltStore, SideStore, or Sideloadly). A free Apple ID expires the app after 7 days and allows at most 3 sideloaded apps. This build drops CarPlay. |
| Mac | Native app exists but is **not published** from CI |

Native builds: download from GitHub Releases when published (`K7-*-android.apk`, `K7-*-win-x64.zip`, `K7-*-linux-x64.flatpak`, or `K7-*-ios-sideload.ipa`), or ask your admin. On iOS, add the AltStore/SideStore source `https://github.com/kaybi-gh/K7/releases/latest/download/apps.json` (see [`altstore/README.md`](../../altstore/README.md)). On Windows, extract the **whole** zip folder and run `K7.exe` from that folder (do not move the exe alone). The app needs the [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (usually already installed with Microsoft Edge). On Linux, K7 ships as a Flatpak: set up Flatpak once if your distribution does not have it (https://flatpak.org/setup/), then `flatpak install --user ./K7-*-linux-x64.flatpak` and `flatpak run com.k7.maui` (or open K7 from the application menu). The install pulls the GNOME Platform runtime for GTK4, WebKitGTK and GStreamer, registers `k7://` for browser sign-in, and the player is already inside the bundle. To update, install the new release's `.flatpak` the same way. On first launch, enter the server address (for example `k7.example.com`). **https** is assumed. Use `http://...` only for plain HTTP on a local network. The app checks that the server responds, then saves the address.

After that first setup, the app **closes** (or exits to the home screen). Open it again and sign in. This restart quirk is a **known limitation** of the native apps.

Change server later: **Settings -> My device -> Device settings -> Change server**, then enter a new address (same close-and-reopen behavior may apply). The web app always uses the server that hosts the page (address shown read-only there).

## Playback

### In the player

- **Quality** for this session. **Auto** follows the link and holds the rung when the server is busy. **Original** is remux / bitstream copy when the codec is playable, or a display-capped encode when it is not. The other entries are ladder encodes at the same or lower resolution. The choice in the player is not saved. Playback starts from **Settings -> Video playback -> Quality**, with one value for Wi-Fi and Internet and one for cellular. Wi-Fi wins when mobile data is also on. Both default to Original. Without the transcode right, a fixed rung is ignored and Auto stays on the copy. An older app or server still plays: Auto is optional, and a master with one quality remains valid
- **Audio** and **subtitle** tracks. Subtitle files your administrator stored next to a video (`.srt`, `.vtt`, `.ass`, `.ssa`) are listed with the tracks of the file. Blu-ray image subtitles (PGS) are drawn by the web player and the Android app, without lowering the video quality; their look cannot be customized. Same-language tracks stay distinct: the menu shows the normalized language, then the original track name in parentheses (VFF, VFQ, France, Canadien, ...)
- **Release** when a movie has several files: the picker shows resolution, audio languages, codec, size, and Local vs Federated instead of repeating the title. Play uses your track-selection settings. The sliders dialog preselects those same preferences; confirming it uses the tracks you picked for that launch only
- **Intro / outro skip** when markers exist and your settings allow it
- **Play on device** for remote control or Chromecast - see [Watching together and casting](#watching-together-and-casting)
- When a **movie** or the **last episode** finishes, the player closes. Other series episodes can offer the next one (optional autoplay countdown)
- On Android TV, an administrator can enable **Playback stats** in the native player menu. The HUD shows the same stream decision as Admin -> streams (Direct / Transmux / Transcode, codecs, reason) plus live HDMI Hz, dropped frames, and buffer

### Trailers

On a movie or series page, the clapperboard opens a trailer when metadata includes one (YouTube from TMDb / TVDB). It plays fullscreen in K7 by default. The Android TV app always opens it in the YouTube app (the YouTube player inside K7 stutters on TV boxes), and falls back to K7 when no YouTube app is installed, so the setting below is not shown there. **Settings -> Video playback -> Open trailers in YouTube** (server default under Admin -> Video playback) sends YouTube to the system app on other native clients and on a TV browser instead. That can leave K7, and on a TV that keeps only one app in memory the system may unload K7. The browser (except TV) always stays in K7. Sites that cannot be embedded still open externally.

### Windows external player (MPC-HC / MPC-BE)

On the Windows app, **Settings -> Video playback -> Advanced** can launch **MPC-HC or MPC-BE** instead of the built-in player. Use this if you already have a kaz / madVR / HDMI bitstream setup.

1. Install MPC-HC (clsid2) or MPC-BE and apply your kaz (or equivalent) settings **inside MPC**.
2. In K7, turn on the MPC switch, confirm the exe path if detection missed it, and save.
3. Map each K7 library root to the Windows folder or SMB share that holds the same files (Settings -> Video playback -> Advanced). Example: server `/data/movies` -> `K:\movies` or `\\NAS\movies`.
4. Close any already-open MPC window so K7 can start a fresh process.

Play then opens that **local file** in MPC when the mapping exists and the file is on disk. Title, duration, and seek thumbnails then match a normal MPC/SMB open. K7 still creates a playback session and follows position through the MPC web interface (`/webport`, default 13579), so continue-watching is kept.

If a library has no mapping, or the mapped file is missing, K7 falls back to HTTP `direct-stream`. That path shows the title `direct-stream`, often a short or incomplete seek bar, and can fail on large HDR / TrueHD remuxes. Resume into MPC still uses `/start` from the last K7 bookmark.

Synced playback, remote control, and Chromecast on that device keep the built-in player (MPC is not driven by remote transport - only a position poll and seek-percent). Taking telecommande of a session already playing in MPC is refused. Next episode, intro skip, and in-app track picking do not run while MPC is playing (pick tracks in MPC). Other devices in the family keep the built-in player.

### Settings

The administrator can set **server-wide defaults**; yours override them (reset available on those pages). Details for video, subtitles, tracks, and audio: see [Customization](#customization).

| Page | Highlights |
|---|---|
| Settings -> Video playback | Default quality for Wi-Fi and Internet and for cellular (Auto, Original, or a rung), intro/outro skip, next-episode auto-play, when the next episode is offered, and the "still watching?" prompt, short skip back/forward duration, subtitle appearance, resume / continue-watching, completion threshold (marks watched; also drives home recommendations and watch stats), seekbar thumbnails, chapter markers, open trailers in YouTube (native apps and TV). On the Android/iOS/Windows apps: per-device audio passthrough (Dolby/DTS over HDMI, including TrueHD and DTS-HD when the HDMI output reports bitstream) and, on Android TV, playback buffer size, HDMI auto frame rate (off by default, or scale on TV / scale on device), and Dolby Vision (native / play as HDR10). On the Windows app: optional **MPC-HC / MPC-BE** external player (see below) |
| Track selection | Preferred audio languages (including Original language), when to show subtitles (Off, Forced only, Full, Hearing impaired), and **Remember audio and subtitle tracks** (on by default): keeps your last choice per movie or per series and reapplies it on the next play (scoped to the active shared profile when one is on, otherwise personal) |
| Settings -> Audio playback | Music preferences: loudness normalization, equalizer, crossfade, autoplay, streaming quality, player behavior, resume / completion threshold. The equalizer, the preamp and the limiter belong to the device you set them on, since they depend on its headphones or speakers: your other devices keep theirs. **Remember music session** (on by default) restores this device paused. The Sessions page lists live playback and saved music queues |
| Settings -> Integrations -> Scrobbling | Connect Last.fm, ListenBrainz, Trakt, or a webhook (Yamtrack, Floppy, Ryot, BetaSeries, custom). ListenBrainz tokens: listenbrainz.org/settings/. Self-hosted webhooks use URLs like `https://yamtrack.yourdomain.tld/webhook/jellyfin/{token}`. Yamtrack / Floppy / Ryot / BetaSeries are movies and episodes only. BetaSeries marks watched on completion only (needs IMDb for movies, TVDB for episodes) and does not show in-progress - API token from betaseries.com/compte/plex. Needs the CanScrobble capability (on for User and Admin). The administrator can turn scrobbling off for the whole server under Admin -> Scrobbling. Shared profile watches scrobble to every member's own accounts. Offline music keeps the profile that was active and scrobbles it when the device is back online. OpenSubsonic plays scrobble only the user who owns the app password |

**Settings -> Video playback** and **Settings -> Audio playback** are split into sections (for
video: default tracks, subtitles, quality, seek bar, intro and outro, next episode, resume, trailers, and
device-only advanced options). On a wide screen the section opens beside the list; on a phone
or TV it opens as its own screen with a back link. Changes are saved as you make them; **Reset
to defaults** and the save indicator sit under the list. The admin pages use the same layout
but keep an explicit Save.

All personal settings work this way: Interface (appearance, home layout, navigation and theme
songs, grouped under one entry with the same list and sub-page layout), Libraries and Social
also save
each change on its own, with the same indicator at the bottom of the page instead of Save and
Cancel buttons. Leaving the page right after a change still sends it.

Interface, Audio playback and Video playback exist on both sides with the same sub-pages:
your own values under Settings, the server defaults under Admin -> Experience. Administrators
get a link in the page header to jump from one to the other on the same sub-page (**Server
defaults** / **My settings**).

Seekbar thumbnails only appear if the server generated them. Chapter markers appear when **Settings -> Video playback -> chapter markers** is on (server default under Admin -> Video playback) and either the file has embedded chapters (for example MKV, when library chapter extraction is enabled) or the episode has intro/outro segments in the library. When both exist in the same time range, the seekbar shows the file chapter and skips a duplicate intro/outro tick. The first play can extract missing chapters automatically.

Theme songs play quietly in the background when you open a series or movie page, and keep playing while you browse related pages (seasons, episodes, and cast person pages). If the theme finishes, it does not restart when you return to the same media. Opening another media with a theme starts (or crossfades to) that theme. Playback fades out when you leave that media context, and also stops (short fade) when you start watching or open a trailer - the theme does not restart when you close the player and stay on that series or movie. Theme songs pause when the app is in the background, and resume from the same position if you come back before they finish. They do not play while music is already playing, and they play once (no loop). Enable them under **Settings -> Experience -> General** (optional per-device disable).

### Touch (phone / tablet)

| Gesture | Action |
|---|---|
| Double-tap left half | Seek backward (configured skip back; default 10 s; repeats accumulate) |
| Double-tap right half | Seek forward (configured skip forward; default 10 s) |
| Vertical drag left half | Brightness (installed apps only, a browser cannot set it) |
| Vertical drag right half | Volume |

In the installed apps, brightness and volume drag zones sit toward the vertical center (and slightly inset from the side edges) so status-bar, edge, and navigation swipes still reach the system. Single tap shows or hides controls when you are not mid-gesture.

### Keyboard and TV (controls hidden)

| Input | Action |
|---|---|
| Left / Right | Short skip (Settings -> Video playback; default 10 s). The seek bar shows up and the next presses go on skipping. Hold to move the cursor on the seek bar |
| Rewind / Fast forward | Short skip using the same rewind / fast-forward durations. Hold to scrub |
| Up / Down | Volume (desktop). On TV, show controls and focus skip intro/outro when it is offered |
| Enter / Select | Skip intro/outro when the skip button is on screen, otherwise show controls with the seek bar focused |

### Keyboard and TV (on the seek bar)

A hint above the bar says which keys to use (OK and Back on a TV, Enter and Esc on a computer). What Left / Right do depends on
**Settings -> Experience -> Display -> Video player look -> Bottom controls**:

| Input | One line (default) | Two lines (bar alone under the buttons) |
|---|---|---|
| Left / Right | Go to the buttons next to the bar | Move the cursor |
| Enter / Select | Start moving the cursor with Left / Right | Play / pause |
| Up / Down | Previous / next button | Up goes to the buttons |

While the cursor moves, playback goes on and a ring marks where it is. Enter / Select plays from the
cursor, Back / Escape cancels. Nothing is confirmed on its own. Phone and tablet gestures do not change.

When **Settings -> Video playback** is set to show the skip button, it appears on its own (controls stay
hidden). Enter / Select skips. After a few seconds the floating button hides, but opening controls
keeps skip available and focusable until the intro/outro chapter ends. Hiding the controls starts a
fresh floating window so skip does not disappear with the transport bar. Auto-skip jumps to the end
of the chapter with no button. Disabled does nothing. After a skip, a small message shows for 1.5 s in
the bottom right corner (above the controls when they are visible). It does not show when the skip ends
the episode or movie.

When an episode ends and a next one exists, K7 shows the next-episode offer (replay, play now,
dismiss). By default the next episode starts after a 15 s countdown. Any key, tap, or pointer
move on the offer stops the countdown. **Settings -> Video playback -> When an episode ends**
picks what happens:

- **Play the next one after a countdown** (default).
- **Offer the next one without a countdown**: the offer stays on screen until you choose.
- **Close the player**: no offer, same as after a movie or the last episode.

**Offer the next episode** picks when the offer comes:

- **At the end of the episode** (default).
- **When the credits start**: a small card shows in the bottom right corner and the video goes on
  behind it. **Play now** (or Enter / Select) starts the next episode, **Watch credits** (or Back)
  closes the card. Left / Right choose between the two while the controls are hidden, instead of
  moving in the video, and stop the countdown. The countdown waits while the video is paused or the controls are on screen,
  and is shorter when less than 15 s of video is left. Letting it run skips any scene after the
  credits. The episode you leave counts as watched. The card comes before the skip outro button and
  the automatic skip. Once it is closed, the skip button takes over, and the usual offer shows at
  the end. K7 must have detected the credits of the episode, otherwise the offer comes at the end.

**Ask if you are still watching** (off by default, countdown mode only) replaces the countdown
with a "Still watching?" confirmation after 2 to 5 episodes played in a row without any
interaction with the player. Starting an episode yourself, or touching the player while it plays,
restarts the count. Without an answer within 2 minutes the player closes, so the device can go
to sleep. In the apps, an offer with no countdown running no longer keeps the screen awake: the
device follows its own sleep delay. These settings follow your account across devices (server default under
Admin -> Video playback).

Skip outro that runs to the end of the file, or leaves 5 seconds or less after it, ends the episode
(next-episode offer / autoplay) instead of playing out a tail of logos or parking on the last frame
of the credits. Seeking the playhead to the end of the file does the
same.

When controls are visible, arrows / D-pad also reach the skip intro/outro button (it is focused
first if it is on screen. Up from play/seek/settings also jumps to it). Enter / Select then skips.

The rest of the app is spatially navigable (arrows / D-pad). Android TV also handles media Play/Pause/Stop, Rewind/Fast-forward, and long-press Select where relevant. When a PIN dialog opens, the number pad is focused immediately so the remote's number keys type digits without an extra Down press.

## Customization

Almost everything personal can be tuned under **Settings**. The administrator may set **server-wide defaults**; your choices override them, and settings pages usually offer a reset to those defaults.

| Area | Where | What you can change |
|---|---|---|
| Profile | Settings -> Account | Avatar, display name (also password, email, PIN, 2FA for password accounts) |
| Look and language | Settings -> Experience -> Display -> Theme and language | Theme (ten built-in, dark and light), accent color, text size, corner style, your own themes, and interface language. Wherever K7 asks for a color, pick it or type its code (`#d9b060`). Follows your account on every device |
| This device | Settings -> My device | Form factor, HDR, and codecs this device can play (containers, video profiles such as HEVC Main / Main 10, audio including AC3/EAC3 when the browser reports them, and subtitles). The K7 server URL (read-only on the web app, change server on native apps) sits with the settings stored only on this device (player, sidebar, downloads, filters). **Show the settings** lists what this device keeps for itself. Clearing those leaves the server URL and sign-in in place |
| Home layout | Settings -> Experience -> Display -> Home | Which rows appear on Home and in which order (drag the handle). Each row of the list sums up its settings (carousel or banner, format or style, number of items, catalog scope, media types, sort), and a reduced live preview under the list follows every change. **Add row** opens a menu with the ready-made rows (the ones already on your home are greyed out: Continue watching, Movies and series for you, Music for you, Popular on this server, Trending this week, Newly added in each library group) and a custom row. You can edit a row (title, libraries, media types, sort, number of items) or delete it. Continue watching is only added from that list, and **Recommended for you** is also a sort you can pick for a row of your own, banner included. The default home recommends in two rows, **Movies and series for you** and **Music for you** (the second only when you have a music library), because posters and album covers do not sit well side by side; a row of your own with that sort and no media type mixes them again. Each row has a display. A **Carousel** shows cards side by side, in **Posters** format (the default) or **Landscape** (wide cards with the backdrop of each title; titles without a backdrop show their poster or cover, cropped). A **Banner** features one title at a time, with its artwork, details and overview, and dots to switch between the first titles of the row (3 to 15, 5 by default); the logo of a title replaces its name when it has one; its style is **Contained** (inside the page margins, rounded corners) or **Full bleed** (edge to edge, the artwork fades into the page; ). A home has no banner or one banner, and the banner is always the first row: the list pins it there. A banner stays still by default; **Auto-advance** makes it move to the next title every 5 to 20 seconds. The current dot fills up to show when the next title comes. It pauses while the pointer is on it or while you move through it with the keyboard, has a pause button, and does not run when your system is set to reduce motion. On TV a banner row shows as a carousel. **Reset to defaults** brings back the home chosen by the administrator. Server defaults scope "newly added" rows by library group so new folders in that group show up automatically. Administrators can instead pin specific libraries when editing the server home layout. **Popularity** sorts by how many people rated the title at the metadata provider. Titles with no rating stay at the end |
| Media cards | Settings -> Experience -> Display -> Media cards | How cards look, with sample cards from your library that follow your choices: title and subtitle under the card (or hidden, down to the artwork alone), extra details (year, runtime, rating, content rating, genre), where the details go (a line under the card, badges on the artwork, or badges shown on hover) and the hover and focus effect (outline, zoom or lift, with the mouse and the keyboard). **Applies to** sets it for every card or gives movies, series or music their own style. Only what is known about a title is shown: runtime, rating, content rating and genre appear on Home, the Explore rows and library grids. Until you change something, cards follow the default style set by an administrator (Admin -> Default experience -> Display -> Media cards); **Reset to defaults** goes back to it. On TV the style applies too; the library grid there only adds the year |
| Media pages | Settings -> Experience -> Display -> Media pages | A sketch at the top follows your choices and takes the shape of the device you are setting up. Each part of movie, series, episode, person and artist pages is set on its own, on every device. **Header style**: **Faded** (the artwork fades into the color of the page, the default), **Clean cut** (it stops on a clean edge and the lists start right under it) or **Banner** (a rounded banner like the one of the home page, with the title and details inside it and the page color around). **Header height**: **Full page** (immersive: the artwork and the title take the whole screen, cast, seasons and suggestions come as you scroll, the default), **Half page** or **Third of the page** (the lists come up under the title and show without scrolling). **Show the poster** adds the poster next to the title on movie and series pages, and the portrait on artist pages. **Lists** shows seasons, cast and similar titles as **Carousels** (one line that scrolls, the default) or as **Grids** (every card at once); **Limit grids to two lines** then folds what is left behind a **Show more** button, handy for a long cast. Movie and series pages end with two rows of other titles, each with its own switch: **You might also like** (the closest titles of the catalog: the ones the metadata provider lists, the ones the other users finished after this one, and the ones that share its genres, studios, people or decade; titles you already played stay in) and **More from** (the other titles of the director of a movie or the creator of a series, when the catalog has at least two). A row you turn off is not computed. All of these combine freely. **Pages**, at the top, tells which pages you are setting up: **All** (the shared settings), or **Movies**, **Series**, **Episodes** or **People**, and the sketch draws the kind you picked; **Seasons** stands apart, next to them, because the page of a season takes none of the shared settings and has its own; a kind of page gets settings of its own on its first change (series that show their seasons at once, movies on a full page), and **Use the shared settings** takes them away again. A phone keeps its stacked page (artwork on top, title under it): the header height is then the height of the artwork, and it shows no poster. A TV follows all of them, grids included: the remote goes through a grid with left and right, and from one line to the next with up and down. **Seasons** has a setting of its own, **Presentation**: **List** (the episodes in a list under the title of the season) or **Grid** (a grid of episode cards under the title). On a TV the page of a season always is a carousel (the selected episode on the whole screen, the episodes in a carousel), so a TV has no **Seasons** to set up. The settings only offer what the device you are setting up can show: no poster for a phone, no **Seasons** and no **Episodes** for a TV, where picking an episode plays it. **Theme songs** (background music on movie and series pages, and the switch that mutes them on this device) have their own panel on this page. These settings can differ per device type, like the theme. Until you set up your media pages or a player, they follow the defaults of the server (an administrator sets them under Admin -> Default experience -> Display -> Media pages / Music player / Video player; **Reset** goes back to them). Every appearance change shows at once on your other open devices: set up the TV from your phone and watch it follow |
| Music player look | Settings -> Experience -> Display -> Music player look | Look of the full screen music player, with a sketch that follows your choices: background (blurred cover, gradient of the cover color, plain dark), layout (cover next to the controls, or a large centered cover), progress (waveform, plain bar, or a **ring** around a round cover, drawn with the waveform or plain, which you can click or drag to seek), cover shape (square or round), title above or below the cover (on a phone, and with the centered layout on other devices; greyed out side by side) and color of the controls (cover or theme accent). **Mini music player**, on the same page, moves it from the navigation bar to a playback bar across the bottom of the screen on desktop, tablet and TV, with shuffle, previous and repeat next to play and next (on a phone it always sits above the bottom bar). Until you change something on this page, it follows what the administrator chose. Can differ per device type |
| Video player look | Settings -> Experience -> Display -> Video player look | Look of the video player, with a sketch that follows your choices: bottom controls on one line or on two (the buttons, then the progress bar under them), play and skip buttons in the middle of the picture (not on TV), poster (or the image of the episode) next to the controls, logo instead of the title, and progress in red or in the theme accent. The browser player and the one of installed apps both follow it. The poster does not show on a narrow screen. Can differ per device type |
| Explore and My Space | Settings -> Experience -> Navigation -> Explore / My space | Which cards the page shows and in which order (drag the handle), with a sketch that follows. A switch hides a card. **Add a card** puts a library group, a collection, a playlist or a page of K7 there; an added card can be edited or removed. A new library group or a new page of K7 comes last, so you never miss it. Hiding a library group here only removes its card: use **Visible media** to stop seeing a library anywhere. **Reset the cards** goes back to what the administrator chose. Your other open devices follow at once. On Explore, the pencil of a library group sets what a click on it opens: its suggestions, its catalog, or the default of the group. That choice is yours alone and does not stop you from following the cards of the administrator |
| Custom navigation | Settings -> Experience -> Navigation -> Shortcuts | Opt-in shortcuts (library groups, collections, playlists, app pages). Administrators can also pin admin pages (dashboard, libraries, diagnostics, and the rest of the admin sidebar). Those pins are hidden for accounts without admin access. The Downloads page shortcut is native apps only. Desktop can show them as a Home row of small cards, or as a thin bar under the top menu. Shortcuts that do not fit the bar width stay in a More menu. Bar pages are Home, Explore, My Space, Settings (including admin, Sessions and My requests), and/or media pages (movies, series, music, catalog, search). Never auth or the player. Optional Home row title (empty hides it). Row pages are Home and/or Explore group feeds (`/explore?library-group=`). The Explore group grid never shows it. Each layout chooses desktop, phone, and/or TV. On phones, only the Home row (never Explore feeds). On TV the bar stays under the top menu, and the Home row sits under the top menu above the hero (Home and Explore feeds) |
| Libraries | Settings -> Experience -> Visible media -> Libraries | Hide libraries you do not want to browse (among those the admin already allows) |
| Hidden media | Settings -> Experience -> Visible media -> Hidden titles | Review and unhide titles you hid yourself. Titles hidden by an administrator stay out of this list unless you are an administrator |
| Video and subtitles | Settings -> Video playback / track selection | Intro skip, short skip durations, subtitle look, resume rules, preferred audio / subtitle languages, open trailers in YouTube - see [Playback](#playback). Native apps also keep per-device audio passthrough, and Android TV adds playback buffer size, HDMI auto frame rate, and Dolby Vision decode. Windows can launch MPC-HC / MPC-BE |
| Music player | Settings -> Audio playback | Music preferences: loudness normalization, crossfade, autoplay, streaming quality, player behavior, resume, remember music session. Equalizer, preamp and limiter are kept on each device |
| Offline | Settings -> Experience -> Downloads and cache | Storage and network rules on native apps - see [Offline downloads](#offline-downloads) |
| Report | Settings -> My device -> Troubleshooting | From Settings -> My device -> Troubleshooting, download a client-only copy without storing it, or send the report. A send stays on this K7 server and is not sent anywhere else. A copy is downloaded only when that switch is on. Leave the recent-playbacks switch on when the problem is a video or a track. The zip then adds the last 5 plays on this device (codecs, resolution, transcode reason, and the file tracks: profile, channels, subtitles, no title and no file name or path) and the live player if one is still open. The zip holds versions, device settings, logs, and those playback details. Secrets, addresses, and personal paths are removed. Send that file to whoever is helping you. An administrator downloads the matching server excerpt from Admin -> Reports |
| About | Settings -> About | Server and client versions link to the matching GitHub release notes. GitHub opens the repository. Documentation opens the user guide, or the docs index for administrators |

**Search settings**, at the top of the settings menu (or Ctrl+K), finds a page or a setting by its name or a related word, and opens it on the right line. Administrators also find the settings of the server there, marked **Server**. Options that few people need are folded under **Show advanced options**; the device remembers when you unfold them.

Settings you did not change follow the defaults of the administrator. What you chose stays yours, whatever the administrator sets later, until you reset it. A setting you chose shows the **value of the server** in a chip, with **Follow the server** next to it. Media pages, media cards, the look of the players, the home layout and the custom navigation each go together: the first change makes the whole page yours, and a mark at the top of the page says so.

**Settings -> Account -> My settings -> Show the differences** lists everything you chose, page by page, with your choice next to the value of the server. The arrow at the end of a line gives that setting back, and **Reset to defaults** does it for all of them. Pages that go together show each of their settings that differs, and one arrow for the whole page. After an update from an older version, some values you never chose may be listed there: older versions copied every setting on the first change.

With a keyboard or a remote, the arrows stay in the menu until you press **Enter** (OK) on an entry, which goes into the page. **Escape** (Back) returns to the menu. From the menu, Up leads to the top bar. In a page with its own list on the left, Enter and Escape work the same way between the list and the settings. When the list and the settings are side by side, stopping on an entry with the arrows already shows it, unless you have changes to save. Up from the first setting leads to the buttons at the top of the page. The parts of the page you are not in are dimmed, except the entry that is open, and the keys to use show at the bottom (for a few seconds on a computer, all the time on TV). Both go away as soon as you use the mouse. In the search, the arrows choose a result, Enter opens it, and Escape clears the text before it closes the search.

Session **quality** stays in the player menu only (not a saved preference).

### Themes

Under **Settings -> Experience -> Display -> Theme and language**, the interface language comes first, then the theme, picked from its preview. Everything else is optional:

- **Accent color** replaces the theme's accent on buttons, links and selection. K7 adjusts it so text stays readable.
- **Text size** and **Corners** apply to the whole app.
- **Applies to** picks which devices you are setting up: **All**, or only computers, phones, tablets or TVs. A type of device uses the shared settings until you change one for it. **Use the shared settings** removes its separate look. While a type is picked, the app previews its look, even on another device.
- **My themes**: create a theme from the colors on screen (nine colors, previewed live across the app), or import one somebody shared. A theme that is too hard to read cannot be saved or imported. Export shows the theme as a small JSON text to copy or download. A theme file only holds a name and colors.

**Reset to defaults** goes back to the look chosen by the administrator and keeps your own themes.

Your own themes stay on your account. An administrator can add **server themes** (Admin -> Default experience -> Display -> Theme and language): they show in everybody's theme list and one of them can be the default theme of the server. To share a theme with everyone, export it and ask an administrator to import it there.

## My Space and libraries

Libraries are on Home (and library browse). What you see depends on admin library / profile access, plus your own library exclusions above.

Paste a movie, series, season, episode, album, or artist URL into Discord, Telegram, Slack, or iMessage. The preview shows that title, overview, and poster (the administrator chooses which of them under Admin -> Content -> Public shares -> Link previews). Opening the link still requires signing in. A public share link gets the same preview, unless it has a password or the administrator turned previews off for share links. Any other page that needs an account (Discover, a playlist, a person) previews as the server itself, with the K7 card and nothing about what the page shows.

**Explore** lists your library groups as category cards. Tapping a card opens that group's feed by default, or the library browse page when its card is set to Browse in **Settings -> Experience -> Navigation -> Explore** (pencil of the card) (admin default: the same page under Admin -> Default experience). Long-press or right-click on a card still offers both destinations. After the groups, a **Discover** card (drawn in the accent color of your theme) opens Discover when your account may use it.

Optional **custom navigation** (Settings -> Experience -> Navigation -> Shortcuts) can pin those groups, a collection or playlist, or pages such as My Space and Sessions, so they are one click from Home (or from a bar under the top menu on desktop and TV). Administrators can pin admin pages too. The Downloads page shortcut is native apps only. Overflow on that bar opens a More menu. The bar can show on Home, Explore, My Space, Settings (including admin, Sessions and My requests), and/or media pages. Choose desktop, phone, and/or TV. On phones, only the Home row. The row can show on Home and/or Explore group feeds (not on phones). On TV the Home row sits under the top menu, above the hero. The Explore group grid never shows it. Home-row cards can match the target (icon, cover, color) or use a custom look. Saving or resetting navigation updates every signed-in device in real time (phone, TV, browser).

**My Space** is your personal corner. Its entries drop the possessive (**Collections**, **Playlists**, **Statistics**, **Downloads**, **Shares**...): they are already yours.

| Area | Notes |
|---|---|
| Playlists | Manual lists and **dynamic playlists** (rules that refresh as the library grows). With AudioMuse, you can also build a **smart playlist** from a text prompt - see [Music discovery](#music-discovery-audiomuse). On phones the header puts title and meta beside the cover. A playlist opens as a single table (title, artist, album, duration, rating), with no view switch. On scroll the header pins under the top menu as a small bar (cover, title, Play icon) when the list can still scroll after shrinking. Shuffle, re-evaluate, Browse in library, edit, and delete hide until you scroll back up. On a phone in landscape the minibar is on from the start so the list can scroll. |
| Collections | Manual shelves and **dynamic collections** (same rules engine as dynamic playlists, shown as a browse grid). Create either from My Space -> Collections (New menu) or from a library catalog Sparkle menu. Collections created from a catalog are scoped to that library group (evaluation + Browse in library). Collections created from My Space stay global for that media type and have no Browse in library action. Dynamic collection items are read-only until you change the rules or re-evaluate. Phone header and compact chrome match playlists (management actions hide when the header shrinks). A collection is of one of two kinds, chosen when you create it: **Collection** or **Wishes** (see [Wishes](#wishes)). The list of My Space -> Collections shows the kind of each one. |
| Hit parade | Shown when you can access at least one music library. Your top music tracks from libraries you can see. Switch Total, Years, Seasons, Months, or a custom date range. Prev/next steps through any year, season, or month. **Me** is your listening (or the active shared profile). **Server** ranks completed listens on this K7 instance for titles you can access. Only plays that met your completion threshold count. |
| Stats / History / Reviews | Your activity and ratings. Watch stats (and home "Recommended for you") only count plays that met your completion threshold; brief opens do not. History still lists incomplete sessions. Under the rankings of titles, Stats lists who and what stands behind the movies and series of the period: **Directors and creators**, **Actors** (the first roles of the cast), **Studios**, **Networks** and **Decades**. They are ranked on the number of titles, a series counting for one whatever the number of episodes, then on the time spent on them; music is left out, and the lists hide with the Music filter. A person opens their page, a studio or a network the library filtered on it. An episode counts for the genres of its series. **Recommended for you** mixes two things: titles that resemble the movies and series you finished last, and titles of your whole catalog (music included) that match your taste, meaning the genres, studios, people and artists you play the most. A title you rated below 4/10 counts against its genres, and one you rated 8/10 or more counts more. Titles you already played or rated are left out, and so are titles you hid. The default home also shows **Because you watched** (titles close to the last movie or series you finished) and **Because you like** (unplayed titles of the genre that most sets you apart, once at least three titles support it). If the administrator configured Trakt and you linked your Trakt account (Settings -> Integrations -> Scrobbling), what Trakt recommends to you is mixed in too, for the titles that are in the catalog; without a linked account Trakt is never asked. Recommendations also use what the other users of the server finished after the same titles as you. **Popular on this server** is a row you can add: the titles the most users played to the end in the last 30 days. In both cases a title only shows up once at least two users played it, and nobody sees who. **Trending this week** is another row you can add: the movies and series of your catalog that are the most watched worldwide this week, including the ones you already played. Settings -> Social -> Sharing and privacy -> **Count what I play in the server activity** takes your plays out of what the others are shown. |
| Downloads | Native apps only - see [Offline](#offline-downloads) |

In the rule editor (dynamic playlists, dynamic collections, advanced browse filters), the field list shows chips next to the fields that only apply to some media: **Movies**, **Series** (seasons and episodes included), **Music** (artists, albums, and tracks). A field with no chip applies to everything. A rule never matches media outside its scope, even with "is empty" or "is not". Original language also works on series; seasons and episodes use the language of their series.

**Shared with me** on playlists and collections keeps the same grid / list / table and adds items others have shared with you. The owner name is shown on those cards (and as a table column). What others see of your playlists, collections, reviews, and history is controlled under [Privacy](#privacy-and-visibility) (and per-item visibility where offered).

An artist page looks like the page of a movie: a wide picture of the artist behind it (the portrait when the server has none yet; an administrator gets one with **Refresh metadata**), the name, the biography and the play, shuffle and download buttons in the hero, then the albums, the similar artists, the members and the top tracks under it. Settings -> Experience -> Display -> Media pages -> **Artists** gives it its own presentation (size of the hero, portrait next to the name, lists or grids). Artist pages list albums and tracks that have a file in the library. A title imported without a matching file stays off that page.

Album pages use the same minibar header. It stays pinned under the top menu while tracks scroll. Compact mode only turns on when the list would still scroll after the header shrinks. On desktop the compact bar also keeps rating, shuffle, review, and more when there is room. On a phone in landscape it starts minimized so the track list can scroll. Keyboard Up/Down on album and playlist track tables stays on the row (play) or the row menu, like library list and table browse.

## Privacy and visibility

Social sharing is **opt-in**. By default, social content scopes are **Nobody**: nothing is shared until **you** widen a scope. The administrator **cannot force you to share** (there is no server-wide "everyone must share history/reviews" switch). They can still limit which libraries or profiles you may access - that is access control, not forced social opt-in. Admin federation social policy and per-peer social toggles only open the pipe; each user must still set **Settings -> Social -> Sharing and privacy** (Share and View) to Federation (or Specific people) for reviews and other social content to cross peers. Share is set on the server that owns the review. View is set on the server where you want to read it. A review is shown on a media page when that server recognizes the same title (TMDB, IMDB, TVDB, MusicBrainz, or the peered file).

Configure this under **Settings -> Social -> Sharing and privacy**. The page opens with one choice for **What I share** and one for **What I want to see**: nothing (or only your own content), the people on your server, or the people on your server and on linked servers (the ones an administrator connected to yours; without any, the choice waits for one). One choice covers every kind of content.

**Choose for each kind of content** unfolds the details. As soon as one line differs, the choice reads **Custom**. You can try a ready-made choice and go back to **Custom** to get your lines back, as long as you stay on the page. A kind of content added by a later version starts private, whatever you chose. Counting what you play in the server activity, without your name, is a separate switch on the same page.

K7 separates **what you share** from **what you want to see**, for reviews, collections, playlists, dynamic playlists, playback history, your taste profile, and your retrospective. You can also blur reviews until you have watched the media.

Your **taste profile** is the summary of what you play: the genres, studios, networks, directors and creators, actors, artists and decades you come back to the most, drawn from the movies and series you watched or rated and from the albums you played or rated. It shows on your own profile page (**My profile**, in the menu of your avatar), where only you see it until you share it; a **My stats** shortcut at the top of it opens My Space -> Stats, which shows the same kinds of things as plain counts over a period of your choice. A profile page has one tab per kind of content it has to show: **Taste**, **Reviews**, **Lists** (collections and playlists) and **Activity** (recent plays). The Taste tab is split in two, **Video** then **Music**, each with its own genres and decades and a line saying what it rests on: the number of movies and series for video, the number of plays and albums for music (an album counts from its first track). A part with nothing to show is left out. In each part a kind is a card that ranks what comes back the most, with a bar for its weight. Directors and creators need two of their titles to show, actors three, since the same faces come back by chance in long casts; someone who directs and acts shows in both cards. A person, an artist, a studio or a network is a link (to the page of the person or artist, or to the library filtered on the studio or network); genres and decades are not, because they span several libraries. Like the rest, it is shared with **Nobody** by default. Other users see it on your profile once you set a Share scope for it, and you see theirs once you set a View scope. It only goes to another server when the administrator opened taste profiles in the federation social policy, and it then travels as names only.

| Scope | Meaning |
|---|---|
| Only me | Only yours (default) |
| Only my server | Same K7 instance |
| My server and linked servers | This server and directly peered servers (not friends-of-friends). The admin pipe is only required for the other servers |
| Specific people | People you pick |

Per-item visibility on playlists or collections can tighten or target sharing further when the UI offers it.

## Public share links

A share link gives someone **without an account** access to one media: they can browse it, play it and, if you allow it, download it. Sharing a series, a season, an album or an artist shares everything below it. Sharing a single episode or track shares only that item.

Sharing is available when the administrator turned public shares on and gave you the right to share (administrators have it by default). Open the menu of a media (card menu, track menu, or the page menu) and choose **Share**.

| Option | Effect |
|---|---|
| Label | A name for your own list of shares |
| Password | Asked before the link opens. At least 6 characters. After 5 wrong passwords in a row the link accepts none for 15 minutes |
| Expiration | The link stops working at that time |
| Maximum number of accesses | One access is counted for each visitor who opens the link. Visitors already in keep their access when the limit is reached. A visitor who comes back more than 24 hours later, or from another browser, counts again |
| Allow playback / Allow download | What visitors can do. Download gives the original file. Turning download off removes the button: it is not copy protection |
| Close once consumed | Movie, episode or track only: the share closes once it was played to the end or downloaded |

The link is shown **once**. If you lose it, generate a new one: the previous link stops working.

Manage your links under **My Space -> Shares**: edit the options, see who opened a link and when, generate a new link, revoke, or delete. **Revoke** closes the share for everyone at once, including people currently watching.

Visitors get the regular player (audio tracks, subtitles, quality, speed) and, for music, a queue limited to the shared tracks. The address shown in their browser stays a working link: they can reload it, reopen it later or open it in another browser. They only see the shared media. They cannot browse the rest of the library, and they never see your ratings, history or playlists. Anyone who has the link (and the password, if you set one) can open it, so share it like you would share a file.

## Retrospective

A retrospective is the review of one calendar year of plays: hours, plays and active days, your rhythm (hours of the day, days of the week, longest streak, busiest day), the months one by one, then your top tracks, artists, albums, movies and series, your genres and decades, and a few moments (the track you looped the most in a day, what you play after midnight, your biggest series binge, the share of what you watched with someone). It also names a **profile** from your habits (night owl, explorer, marathoner, and so on) once the year has at least 20 plays.

It reads as a sequence of slides, one idea per slide, with the artwork of what the slide is about behind it. Use the arrows on screen (with a keyboard or a remote, move the focus to an arrow and press Enter), swipe left or right on a touch screen, click a segment of the progress line to jump to a slide, or open the **contents** button to see every slide by name. The first slide, your profile and the last slide, which sums the year up, show a mosaic of what marked your year. Two slides come before the last one. **Your ratings** counts what you rated and reviewed over the year and lists the titles you rated the highest and the lowest. Rating or reviewing a lot also earns a second title under your profile (sharp critic, tough judge, and so on). **Only you** tells a few facts that set your year apart: an album you played on repeat for a week and never again, an artist you did not know before, a serie you watched to the end, the title nobody else on the server played. Each fact only shows when your year stands out for it, so two retrospectives rarely tell the same ones.

On your own retrospective, the bar above the slides also holds the year, when you have more than one, and the **share** button.

On your own retrospective, a **sound** button plays the track a slide is about while you read. It is off until you turn it on, and what it plays is not added to your history or your stats. On a computer, hover the button to set the volume.

Open it under **My Space -> Retrospective** and pick a year. You can also pin the page in your custom navigation (Settings -> Experience -> Navigation -> Shortcuts). The entry is there when the administrator turned retrospectives on and you may see your stats. Nothing is stored: the retrospective is computed from your playback history each time, so deleting history changes it, and a year in progress keeps moving. Only finished plays count, like in My Space -> Stats, and what you watched as a co-viewer counts as yours.

**Nobody sees your retrospective until you decide so.** There are two ways to show it:

| Way | Who sees it | How |
|---|---|---|
| On your profile | The people of the scope you pick (local server, federation, specific people) | **Settings -> Social -> Sharing and privacy**, line **Retrospective**. Your profile then gets a **Retrospective** tab |
| Public link | Anyone who has the link, without an account | **My Space -> Retrospective**, share button of the story, when the administrator allows them |

Your profile shows the year that just ended; from December on, the current one.

**Share** opens a dialog with both. A public link shows one year. Choose when it expires (7, 30 or 90 days, or never), then copy it. The server keeps a fingerprint of the link, not the link, so it cannot show it to you again later. The list below tells how many times each link was opened and lets you:

- **Renew** a link: it gets a new address that you can copy, and the old address stops opening. Its expiry and its count of openings stay.
- **Revoke** a link, which closes it at once.

Pasted in a chat, a public link previews with the title "2025 retrospective of Ada" (your display name and the year) and nothing else, when the administrator allows link previews with titles.

What others see is the same story told about you ("Ada watched 38 movies"), with less in it: no devices, no server names, no way to open a media from it, no sound, no rank against the other members of the server, and nothing about your ratings and reviews. Viewers on another server and visitors of a public link do not get the artwork either.

## Discover, wishes and requests

K7 can show you movies, series, albums and artists the server does not have yet. Each part is an option of the server, off until the administrator turns it on: you only see what the administrator turned on and what your account may use. The administrator can also leave one kind out (movies, series or music), for the suggestions or for the requests.

**Discover** (Explore -> Discover) has one tab per kind of media the server suggests to you: **Movies**, **Series** and **Music** (with one kind, there are no tabs). The page remembers the last tab on this device, and the address always names the tab shown (`?kind=series`), even when you did not pick it, so the back button, a reload or a shared link bring you back to it. Each tab starts with **Browse by genre**: one card per genre, the genres of what you watched or listened to lately on the server first, each opening Browse on that genre for the kind of the tab (movies, series or albums). Then comes **Picked for you**: titles of that kind in rows that each say why. First the general rows, the same at every visit: what is trending and not on the server, what comes out soon, and what Trakt recommends when you linked your Trakt account. Then the rows about what you watch: because you watched a title, more from a director or an actor you follow, because you like a genre. These come in turn (watched, like, watched, like...) so one reason does not fill the page. The Music tab does the same: new releases and trending albums and artists first, then the rows about the artists you listen to. Opening a title from Discover, from Browse or from the page of an artist and pressing back returns to the same place, with the rows and titles already shown. A search field finds any movie, series, artist or album. The address keeps what you searched, so the back button and a shared link bring the results back. Titles the server already has are left out of the rows; in search results, in Browse and among the releases of an artist they carry an **Available** mark and open their usual page. On the pages of the library (a person, the related movies of a series, a collection) it is the other way round: titles the server has carry no mark, and the others read **Not on the server**, or the state of their request. A series counts as soon as the server has one of its episodes, even while its missing seasons are requested.

Opening a title shows its page, laid out like the page of a movie or a series of the server: artwork, year, duration, genres and overview. **Trailer** plays the trailer when the provider has one. Two more actions follow.

- **Add to my wishes** keeps the title in your default wish collection; **Remove from my wishes** takes it out. **Add to a collection** chooses another wish collection. It is free and unlimited, and it asks nobody for anything. See [Wishes](#wishes).
- **Request** asks the server for the title. The administrator may limit the number of requests over a period (the page shows what you have left) and may review each request before it goes on. Movies, series, albums and whole artists each have their own limit. The limit of series counts seasons: asking for three seasons uses three. At the end of the bar of **Discover**, a chip per limit of the tab shows the number you have left (the **Music** tab has two, albums and artists), in red at zero. Point at it, focus it or touch it for the detail: what is counted, what is left of how many ("3 of 5 left"), over how many days, and, once something is used, when the oldest request counted gives its share back, since each limit counts over a sliding period. It is not shown without a limit, and administrators have none. It updates after a request sent from the page.
- **Which library:** when the server has several libraries of that kind open to requests, the request asks which one the title goes to (a 4K library for example), with the default one already chosen; with one, nothing is asked. A series the server already has goes to the library it is in, and an album or an artist the server has some music of goes to the library of that artist: the window says so instead of asking. Libraries hidden from your account are not offered; when all of them are, you cannot request that kind of title.
- **Quality profile:** when your administrator gave your account this right, the request window also offers the quality profiles of the library (1080p or 4K for example), the usual one already chosen.
- The sheet of a request under **My requests** says where it goes: the library and the quality profile. An administrator may change them when approving it.
- **I want it too:** when another account already asked for the title and the request is still pending, its page shows **I want it too** instead of **Request**. Your voice counts in your own quota, like a request, and you hear when the title arrives, is refused or fails. You never see who else asked: the page says **Requested by you** once you joined, and the request is listed under **My requests**, with the number of accounts waiting. When your quota is reached, the button stays greyed with the reason. For a series, each pending request covers its own seasons and you join it for those seasons; ask for other seasons with **Request** as usual.
- **Withdraw:** while a request is pending, **Withdraw my request** in its sheet under **My requests** takes your voice back and gives your quota back. The request stays for the other accounts; when nobody is left, it is gone.
- Your administrator may set a number of accounts that accepts a pending request on its own: once that many accounts want the title, it goes on without waiting for an administrator, unless an administrator refused that title before.

A request is **Pending** until an administrator approves it, unless your administrator lets your requests of that kind be accepted at once. A title an administrator declined before always waits for an administrator, even then. Once **Approved**, the page shows where it stands when the server can tell: searching, nothing found yet (the service keeps watching and takes the title when a release appears), queued, downloading with a percentage and the time left, paused, stuck (the administrator has a look at the service), importing, then being added to the library (the download service has the file and K7 is adding it to its catalog). It becomes **Available** when the title is on the server, and its page then leads to the regular one. A **Declined** request shows the reason the administrator gave. A title the download service of the server already watches for shows as **Approved** too, with no request to make: it arrives on its own.

A right click on a card (a long press on a touch screen) opens a menu that adds the title to your wishes or removes it, or adds it to another wish collection, without opening its page. When you may request that kind of title, the same menu offers **Request**: it opens the same window as the page of the title, or sends the request at once when there is nothing to choose. On a title someone else is waiting for, it offers **I want it too**. When your quota is reached, **Request** is greyed with **Quota reached**. On a title the server has, or one already accepted or requested by you, the menu says so instead. This works on the Discover rows, Browse, the search of Discover, and the rows of titles on the pages of persons and artists.

Under the hero, the page of a movie or a series lists its **cast and crew**: who directed or created it first, then the actors with their part. Each person opens a page: the usual one when the server has them, otherwise a page with their portrait, their biography and their **movies and series**, each with what the server knows about it (on the server, requested, in your wishes). From there you can open any of those titles and keep or request it, which makes it easy to find everything from one director or one actor. Titles your account may not see are left out of that list.

**Movies among the specials of a series.** TheTVDB lists many anime movies among the specials of their series (Jujutsu Kaisen 0 is special 2 of Jujutsu Kaisen). When the server has such a movie only as a special you can open, its page in Discover says **Already on the server, among the specials of <series> (special N)**, its card and **Open on the server** go to that special, and it cannot be requested again. When the special sits in a library you do not see, you may still request the movie: the request waits for an administrator, who knows the movie is already on the server and decides. The page of a series of your library also has a **Related movies** row with the movies TheTVDB links to its specials: the ones on the server open their page (the movie, or the special), the others open their Discover page, where they can be requested.

**Music** works the same way, with a few things of its own:

- On the **Music** tab, the rows are about music: what the artists you listen to released lately, artists in the vein of one you listen to, the albums the server misses from artists it already has, new releases, and trending albums and artists.
- An artist whose name is written in another alphabet (Japanese, Korean, Cyrillic) shows under its English name when one is known. The title of an album stays as its artist wrote it.
- The page of an **album** is laid out like the page of an album of your library: the cover, the kind (album, EP, single), the name, the artist, the year, the number of tracks and their total length on top, the tracks in a table under it. **Request** asks for that album alone. When your administrator left audio previews on, a play button stands in front of each track Deezer has a preview of: it plays thirty seconds of the track, then goes on with the next one until you stop it. Music playing from the server pauses meanwhile. A track with no button has no preview, often because Deezer lists another edition of the album.
- The page of an **artist** lists what the artist released, one row per kind. Each release opens its own page, so a single album, EP or single can be asked for alone. **Request this artist** asks for several at once: tick the kinds you want (albums by default, EPs, singles), then send. The request then says how many of the albums have arrived; it counts as available from the first one.
- **Follow new releases**, in the same panel, also asks for what the artist releases from now on, with the kinds you ticked. K7 checks once a day. **Upcoming releases only** leaves what is already out alone and only follows. A request with a follow always waits for an administrator, even when requests are approved automatically.
- A followed artist shows **New releases followed** on its page. **Stop following** (on that page, or in the sheet of the request under **My requests**) ends the follow; the albums already asked for stay.
- An artist the server already has can still be requested: the request is about the albums that are missing.
- Your administrator chooses what your account may ask for in music: single albums, the discography of an artist, the new releases of an artist, or none of them, and which kinds of release: albums (live albums, compilations and soundtracks go with them), EPs, singles. A button you are not allowed to use is not shown: an EP or a single you may not ask for stays listed on the page of its artist, without **Request**, and the window of an artist offers only the kinds you may ask for (none to choose when one is left). Following an artist brings only the kinds you may ask for at the time of each release. When you may only follow new releases, **Request this artist** follows the artist from now on and leaves what is already out alone. Your administrator can also give your account its own quotas.
- The page of a **series** lists its **Seasons**, each with where it stands: on the server, partly on the server, requested, or missing. Choosing a missing season opens the request with that season ticked. **Request** opens the same window: tick **The whole series** or the seasons you want, then **Send the request**. Only missing seasons can be ticked, and you cannot tick more seasons than your limit has left; **The whole series** stays off when the missing seasons are more than that. The request is **Available** once each season you asked for is on the server. **My requests** says which seasons a request asks ("Seasons 2, 3") or "Whole series".
- On the page of a series of your library, **Request the missing seasons** in the three-dots menu next to the actions opens the same window, with the seasons the server does not have. It shows whenever your account can do something there: ask for a missing season within your limit, or start a follow the series does not have yet. When only a follow is left (the server has every season, or your account may only follow), it reads **Follow this series**. It needs requests on for series, not Discover: it stays when the server does not suggest series.
- The same window offers two follows. **Upcoming seasons** asks for each new season of the series when it comes out (K7 checks once a day). **While watching** asks for the next season when anyone on the server has two episodes or fewer left to watch in the last season the server has. A series has at most one follow of each kind: a follow somebody already started is not offered. A follow starts when an administrator accepts it, or at once when requests are approved automatically. What a follow asks for is in the name of whoever started it and does not count in their limit. You can start a follow without asking for any season. **The whole series** and **While watching** exclude each other: ticking one turns the other off, since following while watching asks one season at a time. **Upcoming seasons** goes with the whole series or chosen seasons; with **While watching** it would ask nothing more, so ticking **While watching** turns it off. **While watching** alone starts from the first season the server does not have (season 1 for a series that is not on the server): that season is asked when the request is accepted and counts as one season of your limit, then the follow asks the next ones as the series is watched. When that season is already requested, or the server has them all, only the follow starts.
- A followed series shows **Followed** among the actions of its page, the same on the page of a series of your library (a bell icon next to the other icons) and on the page of a series that is not on the server. It reads **Follow waiting** while no follow is approved yet. It opens a menu that lists each follow, marked **Waiting** until an administrator approves it (administrators also see who started it), and **Stop following** for each follow you may stop: whoever started it and the administrators. The seasons already asked for stay. A followed series that still has missing seasons keeps its **Request** action.
- Your administrator chooses what your account may ask for in series: the whole series, single seasons, and each of the two follows. All four are allowed unless your administrator changed it. The window only shows what your account may use: no list of seasons when you may neither choose seasons nor ask for the whole series. When a single thing is left and there is no library to choose, **Request** sends it at once without the window; when the window opens for the library, that single thing is shown on and cannot be changed.

Your statistics page (**My Space -> Statistics**) also sums up your requests and your wishes: how many titles you asked for over the period and where they stand, how many reached the server and how long it took on average, how many titles you wished over the period and how many of them the server now has.

Your administrator can set up notifications that tell when a request is approved, declined or available, when a title of your wishes arrives on the server, or when a problem you reported is closed. They go to the channel the administrator chose (Discord or Telegram for example); your account has no setting for them.

**My requests**, in the menu of your avatar (`/requests`; the former address `/my-space/requests` still leads there), gathers in one list what you asked of the server: your requests and the problems you reported, newest first. When one of your requests (or one you joined) is refused, fails or arrives, a number shows on your avatar and beside **My requests** in its menu, at once and on every device. Opening the page clears it. The sessions playing on your other devices are not part of that number: **My sessions** shows theirs in the menu. Changes older than 30 days are not counted. While the administrator has requests turned off, your requests are not listed and nothing is counted (they are kept and come back when requests are on again); with problem reports off too, the entry leaves the menu and the page says it is turned off. Your wishes are not listed there: they are in your wish collections. Each line says what it is and where it stands. Search by title, or keep one kind (**Requests**, **Problems**) and one status with the filters behind the funnel button; the page remembers them. The list reads on as you scroll. Selecting a line opens its sheet beside the list:

- a **request** shows its status and progress, and the reason when it was declined. While the server fetches the title, the progress moves on its own as long as the sheet is open; for a series, each season you asked for says how many episodes are there and how many are downloading. **Cancel the request** takes it back while it is still pending; **Stop following** ends the follow of an artist. A request a follow made says so (**Origin**).
- a **problem** shows what you reported, the track and your comment, then the answer of the administrator once it is closed. **Cancel the report** takes it back while it is still open.

**Open the title** goes to its page. The entry shows in the menu of your avatar as soon as your account can request titles or report problems.

### Wishes

What you would like the server to have, or want to keep for later, goes into a **wish collection**. Your account has one from the start, **My wishes**: it is the default, the one **Add to my wishes** fills in one click. The address `/my-space/wishes` opens it.

- **From a title the server does not have:** **Add to my wishes** on its page or in the menu of its card. **Add to a collection** offers only wish collections, of the same kind of media or of any kind.
- **From a title of the catalog:** the menu of its page (movie, series, artist, album...) has the same **Add to my wishes** / **Remove from my wishes** entry, and **Add to a collection** for any of your collections.
- **More wish collections:** in My Space -> Collections, **New** and choose the kind **Wishes**, for example one for the films of the weekend. A wish collection is private. **Use for my wishes** in the menu of a wish collection makes it the one the one-click entry fills.
- **My wishes cannot be deleted**, but **Hide from my collections** in its menu keeps it out of the collections list. The **Hidden** filter of My Space -> Collections lists it again, and **Show in my collections** brings it back.
- **When a title arrives**, it stays in its wish collection and becomes the title of the server, with its usual card. If your administrator set it up, a notification tells you once.
- A wish collection mixes the titles of the server with the ones it does not have yet. These keep their own card, with the menu of the titles to discover and **Remove from the collection**.
- When a title is already requested, its page shows where the request stands. It says **Requested by you** when the request is yours; the name of another member who asked is only shown to administrators.
- Wishes work even when Discover and requests are off, as long as your account may keep collections. While Discover is off (or off for that kind of media), a wish stays in its collection but its page says **Discover is turned off**; it opens again when the administrator turns Discover back on.

### Report a problem

When something is wrong with a title of the catalog, tell the administrator from the title itself: **Report a problem** sits in the menu of the page of a movie, a series, a season, an episode, an artist or an album, in the menu of their cards and in the menu of a track. The entry only shows when your administrator turned problem reports on and your account may use them.

1. Choose what is wrong: **Picture**, **Sound**, **Subtitles**, **Details** (title, poster, episodes) or **Other**. Only what fits the title is offered: an artist has no sound, an album no subtitles.
2. Choose the problem. For the sound or the subtitles of a movie or an episode, you can say which track it is about, or leave **None / I do not know**.
3. Add a comment if it helps. **Something else** needs one. Then press **Report**.
4. **Send a playback report to the server** is ticked: it describes your device and the current playback, without personal data, and helps the administrator find the cause. Untick it to send the problem alone. If the report cannot be sent, the problem still is.

You can report several problems on one title, but each problem only once while it is open. The problem then shows under **My requests**. When the administrator resolves or dismisses it, its status changes there, with the note they left.

The search looks in every kind you have, whatever the tab. When a name finds too much, or not the right one, paste the address of the page of the title at TMDB, IMDb or MusicBrainz (an artist or a release group), or type its identifier after the name of its provider: `tmdb:603`, `imdb:tt0133093`, `tvdb:81189` (series only), `mbid:` followed by the identifier of an artist or a release group of MusicBrainz. An identifier without its prefix is searched as a name. What it finds is shown kind by kind (Movies, Series, Artists, Albums), one row to scroll per kind, the kind of the tab first. Movies and series show as soon as they are found, without waiting for the music. **Settings -> Experience -> Navigation -> Discover** starts with what you see of Discover, offered while the administrator lets you see it: **Discover page** turns the page off for you (it leaves Explore; your wishes and requests stay), and **Suggested kinds of media** keeps only the kinds you pick among those you are given. A kind left out disappears for you: its tab, its rows, its search results, the pages of its titles outside the catalog and asking for one. A kind the administrator gives you later shows up on its own. Administrators are offered every kind: they see what the server suggests until they pick others, and a kind the server does not suggest is marked as such. The same page then chooses which rows each tab shows and in which order, the genre shortcuts included: pick **Movies**, **Series** or **Music** above the list, then drag a row to move it, switch it off to hide it. Each tab has its own rows, shown in the order of the list. Rows about you placed next to each other in the list come in turn on the page; a general row placed between them splits them. Until you change something, the page follows the choice of the administrator; **Reset to defaults** goes back to it for every tab, and shows Discover and every kind you are given again.

The same page has **Suggested titles**, which narrows what Discover proposes:

- **Original languages:** open the list and tick the languages you watch, and the general rows (trending, upcoming, because you watched or like) and the Browse view only keep titles made in one of them. With none ticked, every language is kept. The search always finds everything, and so do the rows about a person or from Trakt.
- **Release country:** the release date of a movie in this country says whether it is already released or upcoming in the Browse view.
- **Hide available titles:** the Browse view no longer lists what the server already has.
- **Hide requested titles:** titles a member already requested are no longer proposed.

On the page of a person, the **Known for** row lists titles the server does not have. Their cards open the page of the title and carry the same menu, as long as wishes, Discover or requests are open to your account.

**Browse** (the button next to the search at the top of Discover, or **See all** on a row of movies or series) opens on the kind of the tab: every movie, every series, or the albums from the Music tab, in the same grid as a library: scroll down and more titles load. Choose **Movies** or **Series**, then narrow by genre, by year, or to titles that are **Already released** or **Upcoming**, and pick the order in the last list: most or least popular, top or lowest rated, newest or oldest releases first. Titles the server already has are listed too, marked **Available**: their card opens the usual page. The address keeps the filters, so a filtered view can be bookmarked.

When music is suggested to your account, Browse also has **Music**: albums, EPs and singles from MusicBrainz, with their artist under the title. Narrow them by genre (a fixed list of common genres), by release type (albums, EPs or singles) and by decade, and choose newest or oldest releases first. MusicBrainz knows nothing of popularity or ratings and has no upcoming list, so those choices are not offered for music. It also cannot sort its search by date: each batch of a hundred albums is ordered, but a later batch can hold older albums than the one before, so pick a decade to keep the dates close. A search shows 500 albums at most: narrow it to see others. Albums take a moment longer to load than movies, since MusicBrainz answers about once a second.

An age restriction on your account hides the titles above your age, as in the catalog. An account under a restriction profile has no Discover page and cannot request titles.

## Offline downloads

**Native apps only** (not the web app). Download from movies, episodes, albums, artists, or playlists; manage under **My Space -> Downloads**.

On Android, an ongoing notification keeps transfers running when the app is in the background or swiped away. Force-stopping the app still cancels in-progress downloads.

**Settings -> Experience -> Downloads and cache**: storage limits, Wi-Fi vs mobile data, music cache lookahead. The music cache downloads the next tracks of the queue while you listen, so playback carries on through a short network gap: 3 tracks on Wi-Fi and 2 on mobile data unless you pick another number (0 turns it off). When the cache is full, the oldest cached tracks make room for the next ones; your own downloads are never removed. It follows its own Wi-Fi and mobile settings, not the download switches. When the server cannot be reached, your avatar keeps your initial and picture with a grey dot. A Wi-Fi network without Internet access still counts as online when it reaches your server, so progress is saved on the server as usual. Progress and ratings made offline are stored on the device for that profile. They are sent to the server only after you pick a user on select-profile (or solo auto-login) and the session is online - never during splash, and never onto another profile. If the server does not answer on profile selection, you may be offered **Continue offline**.

## Watching together and casting

### Remote control

Control playback on another logged-in device on the **same server**. From a movie or episode page, open **Play on device** and pick the target without starting playback on the current device. From the player overlay, the same picker hands off the current title. **My sessions** in the account menu lists what is playing on your other devices (remote control, resume here, or open the media page) and saved music queues. The entry is hidden when there is nothing to show. Admins also see a live count of server-wide streams on the Admin item. Needs a live connection to the server.

When playback moves to another device, the previous player can dismiss, switch to remote control, or resume locally. On the remote panel, **X** leaves control without stopping the other device. Stop still ends playback there. The gear menu matches the player overlay (audio, subtitles, speed, aspect ratio). **Open media page** leaves the remote view without stopping playback.

### Chromecast

**Web and Android only.** Use the Chromecast section in Play on device, from the player or straight from a movie or episode page (nothing starts on the current device first). The Cast device (a Chromecast, or an Android TV box with Chromecast built-in) must be on the same network as the phone or browser, and must reach your server at the address the app uses. When the app reaches the server as `localhost` (or `127.0.0.1`), the Chromecast section is hidden: use the server's network address instead.

On Android, the section lists the Cast devices found on the network and shows **Searching for devices...** until one answers. On Android 17, allow local network access when asked, or Cast finds nothing. On the web, **Cast to device** opens the browser's own Cast picker. Casting starts where you are: from the player at the current position, from a page at the resume position. Local playback stops only once the Cast device has loaded the title. If it cannot, a message says so and playback stays on the current device. A downloaded title is still cast from the server, not from the copy on the phone, so the server must be reachable.

While casting, K7 shows a remote for the Cast device: play, pause, seek, volume and stop, with seek previews and chapters on the seek bar. **Resume here** stops the cast and continues on the current device at the same position. Its settings menu picks the audio track and the subtitles: the cast keeps the audio and text subtitles chosen in the player. From a title page, it starts with the tracks picked there, or else with the ones remembered for the title or series and your language preferences, as the player does. Subtitles on the TV follow the color, size, background and shadow set in the video player settings; the Cast device has no K7 fonts, so Manrope and Epilogue show as its sans-serif font. Another audio track reloads the title at the same position (a short pause on the TV). Text subtitles (SRT, ASS, WebVTT) switch at once; the first time a track is shown, the server extracts it, which can take a moment on a large file. Image subtitles (PGS, VobSub) are not offered on Cast. Progress is saved while the title plays on the TV, so resume and Continue watching pick up where it stopped. Stopping the cast from the TV or from the browser's Cast menu also closes that remote in K7.

### Synced playback

Synchronized session with chat, reactions, and shared play/pause/seek: create from **Synced playback** in the menu of your avatar, invite or share the link. Guests can join with a nickname when Guest is active and the invite allows it. **Settings -> Social -> Synced playback** controls invitations on the device and account.

## Shared profiles

Shared profiles let a couple or group watch together with a **shared continue-watching bucket** (**Settings -> Social -> Shared profiles**). Personal continue watching stays separate while the group exists: group watches do not appear in a member's personal continue watching, and activating a shared profile does not show another member's private continue watching. When the group finishes a title, every member gets it marked watched personally, and the session appears in each member's personal playback history and watch stats (not only the person who pressed play). If the shared profile is deleted (or removed because too few members remain), shared continue-watching progress is merged into each member's personal continue watching.

1. Create a profile (name, at least two members, a host, optional PIN).
2. Others cannot add you until you allow shared-profile invitations.
3. The host can set a custom avatar for the profile; otherwise member avatars are stacked.
4. On native apps, pin with **Show on this device**, then pick it on profile selection. Pinned shared profiles stay on that screen for every local user on the device, not only the members. The optional PIN is the only code asked for that card (the host account PIN is not required). Linking a device can pin several shared profiles of that account in the same step. Signing in from the desktop or phone app uses the browser and offers the same account and shared-profile choice when that account has one. The card opens with a member account already on the device. When that link leaves more than one card, the device stops on profile selection. A single new user still opens Home. The eye in edit mode hides a user card on this device until Apply. The account stays, so a shared profile can still open. The pencil card after **Add user** edits that screen. Changes stay on screen until **Apply**. **Cancel** or Back drops them. Apply can remove a user or a pinned shared profile from this device and keep a new order. The account and the shared profile stay on the server. Removing a user who has a PIN on this device asks for that PIN. A shared profile that still exists asks for its PIN too. If that shared profile was deleted and the PIN is forgotten, the card can still be removed while the device is online. A shared profile deleted on the server stays on this screen until someone removes the card there. Last resort, when a PIN is forgotten and no profile on the device can be opened: clear the app data in the system settings, or reinstall. That drops every local card. Accounts and shared profiles on the server stay. Changing the server under Settings -> My device does the same once a profile can still be opened.
5. The host can open **Preferences** for avatar, content restrictions, and playlists shared with members. Playback continue-watching thresholds are configured in **Settings** while the shared profile is active (host only).

While a shared profile is active:

- Home continue-watching is scoped to the profile only. Playback history and watch stats for the profile show group activity while the hat is on. Your personal history and stats include shared-profile sessions for every member of the group (via the acting player and co-viewer credits), not only the person who controlled playback.
- Remembered audio and subtitle tracks (per movie or series) stay on the shared profile, separate from each member's personal memory. The **Remember audio and subtitle tracks** toggle follows the host's video playback setting.
- If you forgot to switch profile, **My space -> History** has a reassign action on each row: move a play to a shared profile you belong to, or back to your personal history (host can also fix another member's play on a profile they host). The same page can remove a history row from **your** history: a personal play is deleted, a shared-profile play only drops you as a participant (other members and the profile history keep it). Use the checklist control to multi-select rows and reassign or remove them in bulk. Delete and reassign are off by default for User accounts (on for administrators). The administrator can enable them per account under Admin -> Users -> capabilities. A personal delete also drops that play from federated social profiles (peers query live sessions, they do not keep a copy). Opting out of a shared play as a co-viewer does not change what peers see for the person who pressed play.
- The effective home layout is the profile's own layout if the host set one, otherwise the server default (never a member's personal layout).
- Content restrictions come from the profile's assigned restriction profile, not the acting member's personal restrictions. Person pages also hide **Known for** (external posters) and any filmography titles the restriction would block. Age restriction on the shared profile (opt-in flag plus viewer date of birth) also applies instead of the member's personal age settings.
- Playlists shared to the profile appear in members' navigation for the duration of the session.
- Reviews stay personal. Leaving may transfer the host; if only one member would remain, the profile is removed.

## Music discovery (AudioMuse)

Optional. The admin connects a self-hosted [AudioMuse AI](https://github.com/NeptuneHub/AudioMuse-AI) under Admin -> Music intelligence (**disabled by default**). When off, AI features are hidden.

When on: similar radios and sonic paths in the **Radios** row of a music library (Explore), intelligent search in the library, similar tracks in the music player, and smart playlists from a text prompt. **Similar discovery** starts from your favorites (and most-played tracks if you have no favorites) and queues neighbors you have not rated yet (track, album, or artist). **Random discovery** hides tracks you already rated, including tracks whose album or artist you rated. Basic radios (random, time capsule, recently added) work without AudioMuse. Without AudioMuse, an artist page still shows **Similar artists** when the administrator configured Last.fm: the artists Last.fm lists as similar, for those that are in your catalog.

### Full screen player on a phone

A tablet held upright and a narrow window get the same player when they have no room for the cover next to the controls.

The top of the screen names what you are playing: the album, artist, playlist or radio. Scroll down, or tap the arrow or the queue button at the bottom, to see the queue. The track, pause and next stay at the top of the queue and of the lyrics. The album of the track is in the menu (three dots), with **Go to album**.

### Lyrics

The microphone button of the full screen music player shows the lyrics of the current track. Synced lyrics scroll with the music, and a click on a line jumps to it. Lyrics come from the tags of the file or from a `.lrc` file next to it. When a track has neither, K7 looks them up on [LRCLIB](https://lrclib.net) the first time you open its lyrics, which takes a second or two, then keeps them for everyone. The administrator can turn this lookup off for a library.

An administrator can correct lyrics in **Edit metadata** on a track, in the **Lyrics** tab. It has one field for synced lyrics (LRC format, `[mm:ss.cc] text`) and one for plain lyrics. The player shows the synced lyrics when there are any, so a correction made only to the plain lyrics is not visible until the synced field is empty. Clearing a field and saving deletes its lyrics. Lock a field to keep K7 from downloading lyrics into it again. A track that LRCLIB does not know shows **No lyrics available**.

### Music session

Refreshing the page or reopening the app brings the mini player back **paused** at the last position on **this device**. Press play to continue. A paused restore is not listed as now playing until then. When the device is online at startup, a session already saved on the server is restored from there. A session removed from the server after that save is dropped locally. A session that only exists on the device, such as one captured offline, is kept and uploaded. A playlist, album, artist, or radio reloads from that source. A queue with no source, such as a search, is kept as stored, up to 100 tracks. When the queue plays through to the end, that saved session is removed. The player stays open on the last track.

A phone session does not take over the web player by itself. The account menu **My sessions** opens a page with two lists. **Now playing** includes playback on this device and on your other devices. **Saved music sessions** keeps each device's queue, including this one (labeled as this device) and OpenSubsonic apps. A device that is already playing music, including this one, is listed only in the live section. A movie or episode on that device leaves the saved music queue visible. A paused restore stays in the saved list until playback starts. Each row shows the current cover, the artist and album or the series name, the playback position, and the device that owns the queue. **View media** on a saved music session opens that track. **Delete** removes that saved session. **Resume** on a saved queue starts playback here. Starting a movie or episode saves the music queue first. The mini player comes back paused at the same position when the video closes. The menu entry stays hidden when both lists are empty. Closing the mini player clears this device's saved session. Closing the Windows app saves the queue first, then the other devices move that playback into saved music sessions. Resume here clears the other device's saved music session and leaves only the playback that just started.

Turn it off under **Settings -> Audio playback -> Remember music session**. Off stops saving, deletes this device's session, and skips restore. Signing in as another user on the same device stops the current queue and restores that user's own saved session.

## External music clients (OpenSubsonic)

K7 works with apps like Symfonium or Feishin over OpenSubsonic.

1. Open **Settings -> Integrations -> External clients** to copy the server URL (and optional QR) and see your K7 username.
2. Create an **app password** with a label (for example Symfonium). The generated password is shown only once, copy it now.
3. In the client, add a Subsonic / OpenSubsonic provider with that URL.
4. Sign in with your **K7 username** and the **app password** (not your K7 account password). Prefer HTTPS when you can.

Stars in those clients use the same ratings as in K7. Listening history updates when the client reports plays. The play queue follows the application that saved it (the client name). Two apps do not overwrite each other, and K7 keeps at most 100 tracks. K7 does not load that queue into its own player. The app asks for it with `getPlayQueue`. Scrobbling from these clients goes to the user who owns the app password. An app password cannot be attached to a shared profile.

## When something goes wrong

| Problem | What to try |
|---|---|
| Playback will not start or buffers a lot | Lower quality in the player; check network; on native apps, confirm the saved server address; ask the admin if the file needs transcoding |
| "This media is still being prepared" | The file is indexed but not analyzed yet, which is normal shortly after it was added or during a first library scan. Asking to play it moves it to the front of the queue, and the page unblocks on its own once analysis finishes |
| No subtitles | Pick a track in the player; check track-selection settings; the file may have no subtitle streams |
| Progress missing / Keep Watching empty | Guests have no personal continue watching or history (admins still see Guest sessions). Offline sync needs a later connection. Keep Watching lists titles with a saved resume position past your threshold (Settings -> Video playback, default 5%), or the next playable episode after you finish one (even at 0% progress). Dismissing an item removes it from Keep Watching without changing your watched state. When a new episode is scanned after you were caught up, it appears once the file is available. Entries age out based on when that next episode became available, not only when you last watched |
| 2FA code rejected | Check the phone's clock; use a recovery code |

Anything else: open Settings -> My device -> Troubleshooting and send the report. The file offered on the device is the client side. An administrator can download the same report with the server excerpt from that moment. Secrets, addresses, and personal paths are already removed. Tell your admin roughly when it happened if you cannot send the file.
