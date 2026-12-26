<!-- english: 330dc89b -->

# Résoudre un problème

Partez de ce que vous voyez, ou de la ligne dans les journaux.

```bash
docker compose logs -f k7-server
```

Les mêmes journaux sont dans `/data/logs`. Pour en écrire plus, mettez `Serilog__MinimumLevel__Default=Debug`.

## K7 ne démarre pas

<details>
<summary>Il ne joint pas la base de données</summary>

`Database__Server` doit être `postgres`, le nom du service, pas `localhost`. Vérifiez aussi le mot de passe.

</details>

<details>
<summary>Il s'arrête aussitôt, à cause d'un secret manquant</summary>

Renseignez `SECURITY__APIKEYS__HASHSECRET` dans `.env`.

</details>

<details>
<summary>Postgres parle de /var/lib/postgresql/data</summary>

Voir [Mettre K7 à jour](upgrade.md#postgres-ne-démarre-plus-après-la-mise-à-jour).

</details>

<details>
<summary>La page d'installation revient à chaque fois</summary>

L'installation n'a jamais été finie, ou le volume de la base a été supprimé.

</details>

<details>
<summary>Comptes et réglages ont disparu après une mise à jour</summary>

`/data` n'est pas sur un volume. Voir [les dossiers](configuration.md#dossiers).

</details>

## Personne ne peut se connecter

<details>
<summary>AntiforgeryOptions.Cookie.SecurePolicy = Always</summary>

Vous utilisez HTTP. Mettez `SECURITY__FORCEHTTPS=false`, ou passez par votre adresse HTTPS.

</details>

<details>
<summary>La page se recharge sans fin</summary>

Le proxy doit envoyer `X-Forwarded-Proto: https`. Voir [Reverse proxy](reverse-proxy.md).

</details>

<details>
<summary>L'application Windows ou Android reste sur la page de connexion</summary>

Utilisez la même adresse `https://` dans l'application et dans le navigateur. En HTTP simple, mettez `SECURITY__FORCEHTTPS=false`.

</details>

<details>
<summary>Failed to determine the https port for redirect</summary>

Rien. Ce message est normal avec le fichier d'exemple.

</details>

## Les médias

<details>
<summary>Aucun fichier trouvé</summary>

La bibliothèque doit utiliser le dossier que K7 voit, comme `/media/movies`.

</details>

<details>
<summary>Accès refusé</summary>

Mettez `PUID` et `PGID` au propriétaire des fichiers.

</details>

<details>
<summary>Les nouveaux fichiers ne sont pas vus : Realtime monitor ... created no watches</summary>

Le dossier est sur un partage réseau. Coupez **Surveillance en temps réel** pour cette bibliothèque et gardez le **Scan périodique (heures)**.

</details>

<details>
<summary>Le même message avec une très grande bibliothèque locale</summary>

Augmentez `fs.inotify.max_user_watches` sur la machine.

</details>

## La lecture

<details>
<summary>Les vidéos s'arrêtent ou ne démarrent pas</summary>

Regardez le **Tableau de bord**, puis l'espace libre de `/data/transcoding`.

</details>

<details>
<summary>L'encodeur matériel échoue</summary>

Voir [Transcodage matériel](transcoding.md#si-ça-ne-marche-pas).

</details>

<details>
<summary>Une seule personne a le problème</summary>

Demandez-lui de baisser la qualité, puis d'[envoyer un rapport](../use/report-problem.md).

</details>

## Lire un rapport

::: where
Administration > Santé > Rapports
:::

Un rapport contient les journaux et les réglages de l'appareil, et ce que faisait le serveur à ce moment-là. Les noms, les adresses et les mots de passe en sont retirés. Vous pouvez le télécharger en un seul fichier, à joindre quand vous [signalez un bug](../feedback.md). **Rapport serveur** en crée un sans appareil.

Le serveur garde cinq rapports par compte, pendant 14 jours.
