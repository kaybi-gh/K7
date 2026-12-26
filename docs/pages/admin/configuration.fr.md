<!-- english: 64bd4530 -->

# Référence de configuration

Tous les réglages que K7 lit au démarrage. Les autres sont dans les pages **Administration**.

Écrivez-les dans `environment` de `k7-server`, avec deux tirets bas entre les niveaux, puis lancez `docker compose up -d`. Plusieurs ont déjà une ligne dans le `docker-compose.yaml` d'exemple : modifiez cette ligne au lieu d'en ajouter une seconde.

> [!TIP]
> Pour garder un secret hors du fichier, ajoutez `__File` à son nom et donnez le chemin d'un fichier : `Database__Password__File=/run/secrets/postgres_password`.

## Serveur

| Réglage | Par défaut | Ce qu'il fait |
|---|---|---|
| `BaseUrl` | `https://localhost:7443` | Adresse publique du serveur. Nécessaire pour relier des serveurs et pour la connexion externe |
| `Server__Name` | Vide | Nom montré aux serveurs liés et dans les aperçus de liens |
| `AllowedHosts` | `*` | Noms d'hôte auxquels K7 répond |
| `Cors__Origins` | Vide | Autres sites autorisés à appeler l'API |

## Base de données

| Réglage | Par défaut | Ce qu'il fait |
|---|---|---|
| `Database__Provider` | `Postgres` | `Postgres` ou `Sqlite` |
| `Database__Server` | `localhost` | Adresse de Postgres |
| `Database__Port` | `5432` | Port |
| `Database__UserID` | `postgres` | Utilisateur |
| `Database__Password` | Vide | Mot de passe |
| `Database__Name` | Vide | Nom de la base. Pour Sqlite, un chemin sans `.db`, comme `/data/k7` |
| `Database__MaxPoolSize` | `50` | Connexions gardées ouvertes avec Postgres |

Sqlite marche, mais il est plus lent. Préférez Postgres pour un serveur que vous gardez.

## Connexion

| Réglage | Par défaut | Ce qu'il fait |
|---|---|---|
| `Authentication__Local__SignInEnabled` | `true` | Connexion avec un mot de passe K7 |
| `Authentication__Local__RegistrationEnabled` | `false` | Tout le monde peut créer un compte |
| `Authentication__Oidc__Enabled` | `false` | Connexion avec un autre service |
| `Authentication__Oidc__Authority` | Vide | Adresse de l'émetteur (issuer) |
| `Authentication__Oidc__ClientId` | Vide | Identifiant du client |
| `Authentication__Oidc__ClientSecret` | Vide | Secret du client |
| `Authentication__Oidc__Scopes` | `openid,profile` | Ce que K7 demande au service |
| `Authentication__Oidc__DisplayName` | `Oidc` | Texte du bouton |
| `Authentication__Oidc__AutomaticAccountCreation` | `true` | Crée le compte à la première connexion |
| `Authentication__Oidc__WebSessionLifetime` | `7.00:00:00` | Durée de connexion du navigateur, ici 7 jours |

Les étapes sont dans [Connexion avec un autre service](oidc.md).

## Sécurité

| Réglage | Par défaut | Ce qu'il fait |
|---|---|---|
| `Security__ApiKeys__HashSecret` | Obligatoire | Secret qui protège les clés API. Le changer les annule toutes |
| `Security__ForceHttps` | `true` | Exige HTTPS. Le fichier d'exemple le met à `false` pour le premier démarrage |
| `Security__TrustPrivateProxies` | `true` | Fait confiance à un proxy sur un réseau privé |
| `Security__KnownProxies` | Vide | Adresses des proxys de confiance. Remplace les réseaux privés |
| `Security__Federation__AllowInsecurePeerHttp` | `false` | Accepte des serveurs liés sans HTTPS |
| `Security__Federation__BlockPrivatePeerUrls` | `false` | Refuse les serveurs liés sur un réseau privé |

## Dossiers

| Réglage | Dans le fichier d'exemple | Ce qu'il contient |
|---|---|---|
| `Paths__Config` | `/data/config` | Les clés du serveur. À garder absolument |
| `Paths__Metadatas` | `/data/metadatas` | Les affiches et les images |
| `Paths__Logs` | `/data/logs` | Les journaux |
| `Paths__Transcoding` | `/data/transcoding` | Les vidéos en cours de conversion. Peut être vidé |
| `Paths__FFMpegBinaryFolder` | Vide | Dossier de ffmpeg, quand ce n'est pas celui de l'image |

Sans un chemin absolu sur un volume, ces fichiers disparaissent quand le conteneur est recréé.

## Premier démarrage

| Réglage | Ce qu'il fait |
|---|---|
| `K7_SETUP_TOKEN` | Choisit le jeton de configuration au lieu de le lire dans les journaux |
| `K7_ADMIN_USERNAME`, `K7_ADMIN_PASSWORD` | Créent l'administrateur sans la page d'installation |
| `K7_ADMIN_EMAIL` | Son adresse e-mail, facultative |

## Conteneur

| Réglage | Par défaut | Ce qu'il fait |
|---|---|---|
| `PUID`, `PGID` | `911` | Utilisateur et groupe qui lisent vos fichiers |
| `DOTNET_GCConserveMemory` | Vide | De 1 à 9. Moins de mémoire, un peu plus de processeur |
| `DOTNET_gcServer` | `0` | `1` pour un gros serveur avec beaucoup de monde |

## Journaux

| Réglage | Par défaut | Ce qu'il fait |
|---|---|---|
| `Serilog__MinimumLevel__Default` | `Warning` | `Debug` écrit beaucoup plus |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Vide | Envoie les journaux vers un collecteur OpenTelemetry |

## Adresses pour vos outils

| Adresse | À quoi elle sert |
|---|---|
| `/alive` | Répond quand K7 tourne |
| `/health` | Répond quand K7 joint aussi sa base de données. À donner à un outil de surveillance comme Uptime Kuma |
| `/openapi/specification.json` | Description de toute l'API, pour vos scripts |
| `/rest` | Adresse OpenSubsonic, pour les applications de musique |

## Fichier d'exemple

`.env` accepte aussi `POSTGRES_USER`, `POSTGRES_DB` et `POSTGRES_PORT`. Ne changez les deux premiers qu'avant le premier démarrage : Postgres ne les relit pas ensuite.
