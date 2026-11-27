# GoodFood — Reporting

Microservice Reporting Data de la plateforme GoodFood : analyse et restitution des données
(statistiques sur les commandes, paiements et livraisons).

- **Stack** : C# / .NET 10, ASP.NET Core (minimal API)
- **Base** : MongoDB (base dédiée)
- **Communication** : REST via l'API Gateway (Kong, préfixe `/reporting/`) + Event Bus
  RabbitMQ (AMQP)

## Fonctionnement

Le Reporting **consomme** les événements commande, paiement et livraison publiés sur
l'exchange commun `goodfood.events` et construit sa propre vue de lecture
(`order_activity`, un document par commande). Il n'interroge jamais la base d'un autre
service. Détails : [docs/EVENTS.md](docs/EVENTS.md).

## Démarrer

```bash
cp .env.example .env          # facultatif : ports, Event Bus d'un autre service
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
| `ASPNETCORE_HTTP_PORTS` | `8080` | port d'écoute |

## Routes

| Route | Accès | Rôle |
| --- | --- | --- |
| `GET /v1/health` | public | `200` si le service et MongoDB répondent, `503` sinon |
| `GET /docs` | — | documentation OpenAPI (`/docs/v1/openapi.json`) |

Erreurs au format des autres services : `{"statusCode", "message", "error"}`.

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

Autres adresses : `REPORTING_TEST_MONGO_URI`, `REPORTING_TEST_EVENT_BUS_URL`. La CI lance
les mêmes services (`.github/workflows/workflow.yml`).

## Contribuer

Gitflow, Conventional Commits, tests obligatoires : voir [CONTRIBUTING.md](CONTRIBUTING.md).
