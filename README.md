# GoodFood — Reporting

Microservice Reporting Data de la plateforme GoodFood : analyse et restitution des données
(statistiques sur les commandes, paiements et livraisons).

- **Stack** : C# / .NET 10, ASP.NET Core (minimal API)
- **Base** : MongoDB (base dédiée)
- **Communication** : REST via l'API Gateway (Kong, préfixe `/reporting/`) + Event Bus
  RabbitMQ (AMQP)
- **Accès** : franchisés (leur restaurant uniquement) et administrateurs, jetons du service Auth

## Fonctionnement

Le Reporting **consomme** les événements commande, paiement et livraison publiés sur
l'exchange commun `goodfood.events` et construit sa propre vue de lecture
(`order_activity`, un document par commande). Il n'interroge jamais la base d'un autre
service. Détails : [docs/EVENTS.md](docs/EVENTS.md).

Il expose des **statistiques d'activité** par période et par restaurant. Détails des routes,
des droits et des indicateurs : [docs/STATISTICS.md](docs/STATISTICS.md).

Il fournit aussi des indicateurs d'**aide à la décision** : produits les plus vendus et leurs
tendances, préférences des clients (options choisies, jours et heures de commande, fidélité).
Détails : [docs/INSIGHTS.md](docs/INSIGHTS.md).

## Démarrer

```bash
cp .env.example .env          # puis renseigner JWT_SIGNING_KEY (même valeur que l'Auth)
docker compose up -d --build  # API + MongoDB + Mongo Express + RabbitMQ
curl http://localhost:3004/v1/health
```

| Brique | Adresse sur la machine |
| --- | --- |
| API | <http://localhost:3004> (documentation OpenAPI : <http://localhost:3004/docs>) |
| MongoDB | `mongodb://localhost:27020` |
| Mongo Express | <http://localhost:8084> |
| RabbitMQ | `amqp://goodfood:goodfood@localhost:5674` (gestion : <http://localhost:15674>) |

Via Kong (dépôt `gateway`) : `http://localhost:8000/reporting/v1/...`. L'API rejoint le réseau
Docker `goodfood` sous l'alias `reporting`, port interne 8080. Voir
[docs/API-GATEWAY.md](docs/API-GATEWAY.md).

Sans Docker pour l'API (dépendances lancées par `docker compose up -d mongo rabbitmq`) :

```bash
Mongo__ConnectionString=mongodb://localhost:27020 \
EventBus__Url=amqp://goodfood:goodfood@localhost:5674/%2f \
Jwt__SigningKey=<clé de l'Auth> \
dotnet run --project src/GoodFood.Reporting.Api
```

## Configuration

Variables d'environnement uniquement, validées au démarrage (le service refuse de démarrer
si une valeur est absente ou invalide).

| Variable | Défaut | Rôle |
| --- | --- | --- |
| `Mongo__ConnectionString` | — (obligatoire) | `mongodb://...` |
| `Mongo__Database` | `reporting` | base dédiée |
| `EventBus__Url` | — (obligatoire) | `amqp://utilisateur:mot-de-passe@hôte:5672/%2f` |
| `EventBus__Exchange` | `goodfood.events` | exchange commun |
| `EventBus__Queue` | `reporting.activity-events` | file du Reporting (file d'erreurs : `<file>.dead-letter`) |
| `EventBus__Prefetch` | `20` | messages reçus d'avance |
| `EventBus__ConsumerEnabled` | `true` | consommation des événements |
| `Jwt__SigningKey` | — (obligatoire, secret) | clé HS256 partagée avec l'Auth (32 caractères au moins) |
| `Jwt__Issuer` | `GoodFood.Auth` | émetteur attendu des jetons |
| `Jwt__Audience` | `GoodFood.Services` | audience attendue des jetons |
| `Reporting__TimeZone` | `Europe/Paris` | fuseau des jours, semaines et mois des statistiques |
| `ASPNETCORE_HTTP_PORTS` | `8080` | port d'écoute |

## Routes

| Route | Accès | Rôle |
| --- | --- | --- |
| `GET /v1/health` | public | `200` si le service et MongoDB répondent, `503` sinon |
| `GET /v1/statistics/activity` | `Franchise`, `Admin` | activité par jour, semaine ou mois |
| `GET /v1/statistics/restaurants` | `Franchise`, `Admin` | activité par restaurant |
| `GET /v1/insights/products` | `Franchise`, `Admin` | produits les plus vendus et tendances |
| `GET /v1/insights/preferences` | `Franchise`, `Admin` | préférences des clients |
| `GET /docs` | — | documentation OpenAPI (`/docs/v1/openapi.json`) |

Erreurs au format des autres services : `{"statusCode", "message", "error"}`.

## Résilience (SCRUM-126)

- `GET /v1/health` répond `503` si MongoDB ne répond pas en 2 s, sous les 2 s que Kong accorde
  à sa vérification (toutes les 5 s, Reporting écarté après 3 échecs).
- MongoDB : serveur cherché 5 s au plus. RabbitMQ : consommation hors requête, messages
  rejoués ou mis en file d'erreur sans bloquer l'API.
- Arrêt propre sur `SIGTERM` (natif dans ASP.NET Core). Aucun état en mémoire : plusieurs
  instances peuvent tourner, la file `reporting.activity-events` répartit les messages et les
  doublons sont ignorés.

## Journaux

JSON sur la sortie standard, une ligne par requête (méthode, chemin, statut, durée) avec
l'identifiant `kongRequestId` (en-tête `X-Kong-Request-Id` de Kong). Ni chaîne de requête, ni
en-têtes, ni données personnelles.

## Tests

Les tests d'intégration utilisent le MongoDB et le RabbitMQ du docker-compose (base, exchange
et file propres à chaque test) :

```bash
docker compose up -d mongo rabbitmq
dotnet format --verify-no-changes
dotnet build --configuration Release -warnaserror
dotnet test
```

La CI mesure aussi la couverture et exige 85 % des lignes et 80 % des branches :

```bash
dotnet test --collect:"XPlat Code Coverage" --results-directory coverage
python3 scripts/check-coverage.py coverage/*/coverage.cobertura.xml 85 80
```

Autres adresses : `REPORTING_TEST_MONGO_URI`, `REPORTING_TEST_EVENT_BUS_URL`. La CI lance
les mêmes services (`.github/workflows/workflow.yml`).

## Contribuer

Gitflow, Conventional Commits, tests obligatoires : voir [CONTRIBUTING.md](CONTRIBUTING.md).
