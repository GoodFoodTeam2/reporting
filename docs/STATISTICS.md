# Statistiques d'activité — Microservice Reporting

Routes de statistiques sur les commandes, paiements et livraisons (SCRUM-106), à utiliser
par le tableau de bord (SCRUM-120). Via Kong : `http://localhost:8000/reporting/v1/statistics/...`.

## Accès

| Rôle (jeton de l'Auth) | Données visibles |
| --- | --- |
| `Admin` | tous les restaurants, ou un seul avec `restaurantId` |
| `Franchise` | son restaurant uniquement (claim `restaurant_id`) ; `restaurantId` facultatif, refusé (`403`) s'il désigne un autre restaurant |
| autre rôle | `403` |

Kong vérifie déjà le jeton et le rôle ; le Reporting les vérifie aussi (signature HS256,
`iss` = `GoodFood.Auth`, `aud` = `GoodFood.Services`, expiration) et applique la restriction
au restaurant, que Kong ne connaît pas.

| Code | Cas | `message` |
| --- | --- | --- |
| `400` | paramètres invalides | ex. « La date de début (from) doit précéder la date de fin (to) » |
| `401` | jeton absent, mal signé, expiré, autre émetteur ou audience | « Jeton absent, invalide ou expiré » |
| `403` | rôle non autorisé | « Accès réservé aux franchisés et aux administrateurs » |
| `403` | franchisé sans restaurant | « Aucun restaurant n'est associé à votre compte » |
| `403` | franchisé, autre restaurant demandé | « Accès limité aux données de votre restaurant » |

## Paramètres

| Paramètre | Défaut | Règle |
| --- | --- | --- |
| `from` | 29 jours avant `to` | `AAAA-MM-JJ`, inclus |
| `to` | aujourd'hui | `AAAA-MM-JJ`, inclus ; au plus 366 jours entre `from` et `to` |
| `period` | `day` | `day`, `week` (lundi → dimanche) ou `month` (`/activity` seulement) |
| `restaurantId` | — | voir « Accès » (`/activity` seulement) |

Les dates sont des jours du fuseau `Europe/Paris` (réglable : `Reporting__TimeZone`) : une
commande passée à 00:30 à Paris compte pour ce jour-là, même s'il est encore la veille en UTC.

## `GET /v1/statistics/activity`

Totaux de la période et découpage par jour, semaine ou mois. Chaque période du découpage est
présente, même sans activité (courbes continues) ; la première et la dernière sont tronquées
aux bornes demandées (`start`, `end` inclus).

```json
{
  "from": "2026-11-16",
  "to": "2026-11-18",
  "period": "day",
  "timeZone": "Europe/Paris",
  "restaurantId": "0193a5b0-…",
  "totals": {
    "orders": { "placed": 2, "paid": 2, "cancelled": 1, "completed": 0, "averageBasketCents": 1750 },
    "payments": { "accepted": 2, "acceptedAmountCents": 3500, "refused": 1, "refunded": 1, "refundedAmountCents": 1000, "netRevenueCents": 2500 },
    "deliveries": { "delivered": 2, "failed": 0, "cancelled": 0, "averageDeliveryMinutes": 37.5 }
  },
  "periods": [
    { "start": "2026-11-16", "end": "2026-11-16", "orders": { … }, "payments": { … }, "deliveries": { … } }
  ]
}
```

## `GET /v1/statistics/restaurants`

Un total par restaurant actif sur la période, du plus gros chiffre d'affaires
(`payments.netRevenueCents`) au plus petit. Un franchisé ne reçoit que son restaurant.

```json
{
  "from": "2026-11-16",
  "to": "2026-11-18",
  "timeZone": "Europe/Paris",
  "restaurants": [
    { "restaurantId": "…", "restaurantName": "GoodFood Paris", "orders": { … }, "payments": { … }, "deliveries": { … } }
  ]
}
```

## Définition des indicateurs

Chaque fait est compté **à sa propre date** : une commande passée le 30 et livrée le 1er
compte dans `orders.placed` du 30 et dans `deliveries.delivered` du 1er. Montants en centimes.

| Indicateur | Définition | Date retenue |
| --- | --- | --- |
| `orders.placed` | commandes validées par le client (payées ou non) | `submittedAt` |
| `orders.paid` | commandes passées au statut `paid` | changement de statut |
| `orders.cancelled`, `orders.completed` | commandes annulées, terminées | changement de statut |
| `orders.averageBasketCents` | moyenne de `grandTotalCents` des commandes payées dans la période (`null` sans commande payée) | statut `paid` |
| `payments.accepted`, `acceptedAmountCents` | paiements acceptés et leur montant | `payment.accepted` |
| `payments.refused` | paiements refusés (un client peut réessayer : plusieurs refus pour une commande) | `payment.refused` |
| `payments.refunded`, `refundedAmountCents` | paiements remboursés et leur montant | `payment.refunded` |
| `payments.netRevenueCents` | chiffre d'affaires encaissé : accepté − remboursé (frais de livraison compris, remises déduites) | — |
| `deliveries.delivered`, `failed`, `cancelled` | livraisons effectuées, en échec, annulées | changement de statut |
| `deliveries.averageDeliveryMinutes` | durée moyenne entre le départ du livreur (`in_delivery`) et la livraison (`delivered`), 1 décimale | `delivered` |

Les montants sont additionnés sans conversion : toutes les commandes sont aujourd'hui en
euros (`EUR`). Une commande dont le restaurant n'est pas encore connu (seul son paiement est
arrivé) n'est pas comptée tant que `order.created` ou `order.status_changed` n'a pas été reçu.
