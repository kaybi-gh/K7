# Install the app

Put K7 on your phone, your TV or your computer. On a Mac, a Chromebook or a game console, use the browser: open the address of the server.

:::: tabs

::: tab Android

For a phone, a tablet or a TV with Android.

1. On the device, open the [latest version](https://github.com/kaybi-gh/K7/releases/latest) and download the file ending in `android.apk`. On a TV, use an app such as Downloader, or a USB stick.
2. Open the file. Android asks you to allow installation from this source: accept.

To update, install the file of the new version the same way. Your sign-in stays.

:::

::: tab Fire TV and Fire tablets

Install K7 from the [Amazon Appstore](https://www.amazon.com/gp/product/B0HQQ52DXF). It keeps the app up to date.

:::

::: tab Windows

1. Open the [latest version](https://github.com/kaybi-gh/K7/releases/latest) and download the file ending in `win-x64.zip`.
2. Extract the **whole** folder.
3. Run `K7.exe` from that folder. Do not move the program alone.

:::

::: tab Linux

1. Set up [Flatpak](https://flatpak.org/setup/) if your system does not have it.
2. Open the [latest version](https://github.com/kaybi-gh/K7/releases/latest) and download the file ending in `linux-x64.flatpak`, then run:

```bash
flatpak install --user ./K7-*-linux-x64.flatpak
flatpak run com.k7.maui
```

To update, install the file of the new version the same way.

:::

::: tab iPhone and iPad

In AltStore or SideStore, add this source, then install K7 from it:

```text
https://github.com/kaybi-gh/K7/releases/latest/download/apps.json
```

With a free Apple ID, the app has to be renewed every 7 days, and Apple allows 3 apps installed this way.

This app is recent: expect a few bugs, and [report them](../feedback.md).

:::

::::

## First launch

::::: steps

### Enter the address of the server

For example `k7.example.com`. K7 uses `https` on its own. Type `http://` in front only for a server on your home network without a certificate.

### Sign in

See [First steps](first-steps.md).

:::::

## Change server later

::: where
Settings > My device > Change server
:::

The app signs out every account on this device, then asks for the address of the new server.

What each app can do is in [Apps and devices](../features/apps.md).
