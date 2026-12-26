<!-- english: 540b0a9b -->

# Installer l'application

Mettez K7 sur votre téléphone, votre télé ou votre ordinateur. Sur un Mac, un Chromebook ou une console de jeu, utilisez le navigateur : ouvrez l'adresse du serveur.

:::: tabs

::: tab Android

Pour un téléphone, une tablette ou une télé sous Android.

1. Sur l'appareil, ouvrez la [dernière version](https://github.com/kaybi-gh/K7/releases/latest) et téléchargez le fichier qui finit par `android.apk`. Sur une télé, utilisez une application comme Downloader, ou une clé USB.
2. Ouvrez le fichier. Android demande d'autoriser l'installation depuis cette source : acceptez.

Pour mettre à jour, installez de la même façon le fichier de la nouvelle version. Vous restez connecté.

:::

::: tab Fire TV et tablettes Fire

Installez K7 depuis l'[Amazon Appstore](https://www.amazon.com/gp/product/B0HQQ52DXF). Il garde l'application à jour.

:::

::: tab Windows

1. Ouvrez la [dernière version](https://github.com/kaybi-gh/K7/releases/latest) et téléchargez le fichier qui finit par `win-x64.zip`.
2. Extrayez le dossier **en entier**.
3. Lancez `K7.exe` depuis ce dossier. Ne déplacez pas le programme seul.

:::

::: tab Linux

1. Installez [Flatpak](https://flatpak.org/setup/) si votre système ne l'a pas.
2. Ouvrez la [dernière version](https://github.com/kaybi-gh/K7/releases/latest) et téléchargez le fichier qui finit par `linux-x64.flatpak`, puis lancez :

```bash
flatpak install --user ./K7-*-linux-x64.flatpak
flatpak run com.k7.maui
```

Pour mettre à jour, installez de la même façon le fichier de la nouvelle version.

:::

::: tab iPhone et iPad

Dans AltStore ou SideStore, ajoutez cette source, puis installez K7 depuis celle-ci :

```text
https://github.com/kaybi-gh/K7/releases/latest/download/apps.json
```

Avec un identifiant Apple gratuit, l'application est à renouveler tous les 7 jours, et Apple autorise 3 applications installées de cette façon.

Cette application est récente : quelques bugs sont possibles, et [les signaler](../feedback.md) aide à les corriger.

:::

::::

## Premier lancement

::::: steps

### Saisir l'adresse du serveur

Par exemple `k7.example.com`. K7 utilise `https` de lui-même. Tapez `http://` devant uniquement pour un serveur de votre réseau local sans certificat.

### Se connecter

Voir [Premiers pas](first-steps.md).

:::::

## Changer de serveur plus tard

::: where
Paramètres > Mon périphérique > Changer de serveur
:::

L'application déconnecte tous les comptes de cet appareil, puis demande l'adresse du nouveau serveur.

Ce que sait faire chaque application est dans [Applications et appareils](../features/apps.md).
