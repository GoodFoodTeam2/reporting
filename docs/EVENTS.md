# Événements — Microservice Reporting

Événements de l'Event Bus (RabbitMQ) consommés par le Reporting. Le Reporting ne publie
aucun événement.

> Conventions communes (enveloppe, versions, publication, consommation) et contrat complet de
> chaque événement : **catalogue d'événements du dépôt `gateway`** (`docs/EVENTS.md`,
> SCRUM-110). Ce fichier décrit ce que le Reporting en lit. Toute évolution d'un événement se
> décrit d'abord dans le catalogue commun.

## Topologie

```
goodfood.events (topic, durable)
  ├─ order.created ───────────┐
  ├─ order.status_changed ────┤
  ├─ payment.accepted ────────┤
  ├─ payment.refused ─────────┼─▶ reporting.activity-events (file quorum, durable)
  ├─ payment.refunded ────────┤        │ message refusé
  └─ delivery.status_changed ─┘        ▼
        reporting.activity-events.dead-letter (exchange fanout) ─▶ reporting.activity-events.dead-letter (file)
```

- Le Reporting déclare sa topologie au démarrage (sans effet si elle existe).
- **File d'erreurs** (`reporting.activity-events.dead-letter`) : messages refusés, à examiner à
  la main. En local : interface RabbitMQ sur <http://localhost:15674> (goodfood / goodfood),
  onglet *Queues*. La raison du refus est journalisée par le Reporting (log `ERROR`).

## Enveloppe

Format commun publié par la Commande et la Livraison :

```json
{
  "id": "UUID v7 de l'événement",
  "type": "order.created",
  "version": 1,
  "occurredAt": "2026-11-18T10:00:00.000Z",
  "source": "order-service",
  "data": { }
}
```

Seule la version 1 de chaque type est lue. Livraison « au moins une fois » : le Reporting
dédoublonne par `id` (collection `processed_events`, conservée 30 jours).

## Événements consommés

Seuls les champs listés sont lus ; les autres sont ignorés. Les données personnelles
(adresse, nom, téléphone du client, raison d'un échec de livraison) ne sont **pas** copiées.

### `order.created` (Commande)

| Champ | Usage |
| ----- | ----- |
| `orderId`, `orderNumber`, `restaurantId`, `customerId` | obligatoires |
| `restaurantName` | facultatif (libellé dans les statistiques) |
| `submittedAt` | date de la commande (période) |
| `currency`, `totals.itemsTotalCents`, `totals.shippingTotalCents`, `totals.grandTotalCents` | obligatoires |
| `totals.discountTotalCents`, `totals.taxTotalCents` | facultatifs (0 par défaut) |
| `items[].productId`, `name`, `quantity` (> 0), `unitPriceCents`, `lineTotalCents` | produits commandés (aide à la décision, SCRUM-107) |
| `items[].choices[].optionLabel`, `label` | facultatif (absent : aucun choix) ; si présent, les deux libellés sont obligatoires. Choix du client pour les options (préférences clients, SCRUM-107) |

### `order.status_changed` (Commande)

| Champ | Usage |
| ----- | ----- |
| `orderId`, `restaurantId` | obligatoires |
| `to` | `paid`, `preparing`, `completed` ou `cancelled` |
| `changedAt` | date du changement |

### `payment.accepted`, `payment.refused`, `payment.refunded` (Commande)

Le statut est donné par le type de l'événement.

| Champ | Usage |
| ----- | ----- |
| `paymentId` | UUID, obligatoire |
| `orderId` | commande payée (le paiement ne porte pas le restaurant : il est rattaché par la commande) |
| `amountCents`, `currency`, `provider` | obligatoires |
| `occurredAt` | date du paiement (à défaut, celle de l'enveloppe) |

### `delivery.status_changed` (Livraison)

| Champ | Usage |
| ----- | ----- |
| `deliveryId`, `orderId`, `restaurantId` | obligatoires |
| `to` | `pending_payment`, `scheduled`, `preparing`, `ready` (commande prête, en attente du livreur), `in_delivery`, `delivered`, `failed` ou `cancelled` |
| `changedAt` | date du changement (durée de livraison : `in_delivery` → `delivered`) |

## Vue construite : `order_activity`

Un document par commande, complété par chaque événement :

```json
{
  "_id": "id de la commande",
  "orderNumber": "GF-20261118-0001",
  "restaurantId": "…",
  "restaurantName": "GoodFood Lyon",
  "customerId": "…",
  "submittedAt": "2026-11-18T10:00:00Z",
  "currency": "EUR",
  "totals": { "itemsTotalCents": 2400, "shippingTotalCents": 300, "discountTotalCents": 200, "taxTotalCents": 227, "grandTotalCents": 2500 },
  "items": [{ "productId": "…", "name": "Burger", "quantity": 2, "unitPriceCents": 1000, "lineTotalCents": 2000, "choices": [{ "optionLabel": "Cuisson", "label": "À point" }] }],
  "statusDates": { "paid": "2026-11-18T10:05:00Z" },
  "payments": { "<paymentId>": { "amountCents": 2500, "currency": "EUR", "provider": "stripe", "statusDates": { "accepted": "2026-11-18T10:05:00Z" } } },
  "delivery": { "deliveryId": "…", "statusDates": { "in_delivery": "…", "delivered": "…" } },
  "activityDates": ["2026-11-18T10:00:00Z", "2026-11-18T10:05:00Z", "…"],
  "updatedAt": "…"
}
```

- Chaque événement ne fait que **fixer** des valeurs (`$set`, `$addToSet`), sans incrément :
  rejouer un événement ne change rien, et **l'ordre d'arrivée est indifférent** (un paiement
  reçu avant `order.created` est conservé ; la commande est complétée à son arrivée).
- `activityDates` regroupe toutes les dates de la commande, indexée avec `restaurantId` :
  retrouver les commandes actives sur une période, pour un restaurant ou pour tous.

## Traitement des erreurs

| Situation | Décision |
| --------- | -------- |
| Traité, ou déjà traité (message rejoué) | acquitté |
| Message illisible, champ obligatoire manquant, montant négatif ou décimal, statut ou version inconnus | file d'erreurs |
| Erreur inattendue (bogue) | file d'erreurs, log `ERROR` avec l'exception |
| MongoDB indisponible | nouvel essai sur place (attente croissante jusqu'à 30 s), sans perdre le message |
| RabbitMQ indisponible | nouvel essai de connexion au démarrage ; reconnexion automatique ensuite |

Un message n'est acquitté qu'une fois traité : un arrêt du service pendant un traitement ne
le perd pas, RabbitMQ le relivre.

## Tester avec la Commande en local

Chaque dépôt lance son propre RabbitMQ, pratique pour travailler seul. Pour recevoir les
événements de la Commande et de la Livraison lancées sur la même machine, brancher tous les
services sur le **bus commun** du dépôt `gateway` (lancé avec Kong, `docker compose up -d`),
dans `.env` :

```bash
EVENT_BUS_URL_FROM_DOCKER=amqp://goodfood:goodfood@event-bus:5672/%2f   # API dans Docker
```

ou, avec `dotnet run` : `EventBus__Url=amqp://goodfood:goodfood@localhost:5670/%2f`.
