# Aide à la décision — Microservice Reporting

Indicateurs basés sur les ventes et les préférences des clients (SCRUM-107), pour ajuster
l'offre. Via Kong : `http://localhost:8000/reporting/v1/insights/...`.

## Accès et paramètres

Mêmes droits et mêmes codes d'erreur que les statistiques ([STATISTICS.md](STATISTICS.md)) :
`Admin` voit tous les restaurants ou un seul (`restaurantId`), `Franchise` son restaurant
uniquement, autre rôle `403`.

| Paramètre | Défaut | Règle |
| --- | --- | --- |
| `from` | 29 jours avant `to` | `AAAA-MM-JJ`, inclus |
| `to` | aujourd'hui | `AAAA-MM-JJ`, inclus ; au plus 366 jours entre `from` et `to` |
| `restaurantId` | — | voir « Accès » |
| `limit` | `20` | nombre de produits renvoyés, de 1 à 100 (`/products` seulement) ; sinon `400` « La limite (limit) doit être un entier entre 1 et 100 » |

Dates, jours de la semaine et heures dans le fuseau `Europe/Paris` (`Reporting__TimeZone`).

## Ventes retenues

Une commande est une **vente** de la période si elle est passée au statut `paid` dans la
période (date du paiement) et n'a **jamais été annulée**. Une commande annulée après coup
disparaît donc des indicateurs, y compris des périodes passées. Les commandes dont le détail
n'est pas encore connu (`order.created` pas encore reçu) ne sont pas comptées.

> Différence avec `/v1/statistics` : les statistiques comptent chaque fait à sa date (une
> commande payée puis annulée compte dans `paid` **et** dans `cancelled`) ; l'aide à la
> décision ne garde que les ventes effectives.

## `GET /v1/insights/products`

Produits vendus, du plus vendu (quantité) au moins vendu, comparés à la **période précédente
de même durée** (16-18 novembre → 13-15 novembre). Un produit vendu seulement sur la période
précédente apparaît en fin de liste (quantité 0, tendance `down`).

```json
{
  "from": "2026-11-16",
  "to": "2026-11-18",
  "previousFrom": "2026-11-13",
  "previousTo": "2026-11-15",
  "timeZone": "Europe/Paris",
  "restaurantId": "0193a5b0-…",
  "orders": 42,
  "products": [
    {
      "productId": "…",
      "name": "Burger",
      "quantity": 30,
      "revenueCents": 30000,
      "orders": 25,
      "customers": 20,
      "repeatCustomers": 4,
      "previousQuantity": 24,
      "quantityChangePercent": 25.0,
      "trend": "up"
    }
  ]
}
```

| Indicateur | Définition |
| --- | --- |
| `orders` (racine) | ventes de la période, tous produits confondus |
| `quantity` | quantité vendue |
| `revenueCents` | somme des `lineTotalCents` du produit (options comprises ; hors frais de livraison et remises sur la commande) |
| `orders` (produit) | commandes contenant le produit (une commande compte une fois, même avec plusieurs lignes du produit) |
| `customers`, `repeatCustomers` | clients distincts ; clients l'ayant acheté dans au moins 2 commandes de la période |
| `previousQuantity` | quantité vendue sur la période précédente |
| `quantityChangePercent` | `(quantity − previousQuantity) / previousQuantity × 100`, 1 décimale ; `null` si `previousQuantity` = 0 |
| `trend` | `new` (rien sur la période précédente), `up`, `down` ou `stable` (quantité identique) |
| `name` | nom du produit dans la commande la plus récente (le produit a pu être renommé) |

## `GET /v1/insights/preferences`

```json
{
  "from": "2026-11-16",
  "to": "2026-11-18",
  "timeZone": "Europe/Paris",
  "restaurantId": null,
  "orders": 42,
  "customers": { "total": 30, "returning": 8, "returningRatePercent": 26.7, "averageOrdersPerCustomer": 1.4 },
  "options": [
    {
      "option": "Cuisson",
      "quantity": 20,
      "choices": [
        { "label": "À point", "quantity": 12, "sharePercent": 60.0 },
        { "label": "Saignante", "quantity": 8, "sharePercent": 40.0 }
      ]
    }
  ],
  "weekdays": [{ "day": "monday", "orders": 5, "sharePercent": 11.9 }, "… jusqu'à sunday"],
  "hours": [{ "hour": 0, "orders": 0, "sharePercent": 0.0 }, "… jusqu'à 23"]
}
```

| Indicateur | Définition |
| --- | --- |
| `customers.total`, `returning` | clients distincts ayant commandé ; clients ayant commandé au moins 2 fois |
| `customers.returningRatePercent` | `returning / total × 100`, 1 décimale (`null` sans client) |
| `customers.averageOrdersPerCustomer` | ventes / clients, 2 décimales (`null` sans client) |
| `options` | choix des clients pour les options des produits (`items[].choices` de `order.created`), regroupés par libellé d'option tous produits confondus, sans tenir compte de la casse ; pondérés par la quantité commandée |
| `options[].choices[].sharePercent` | part de la valeur parmi les choix de l'option, 1 décimale |
| `weekdays` | ventes par jour de la semaine (lundi → dimanche, toujours 7 entrées), selon l'heure locale de la commande (`submittedAt`) |
| `hours` | ventes par heure locale de la commande (0 → 23, toujours 24 entrées) |

Les commandes reçues avant SCRUM-107 n'ont pas de choix enregistrés : elles comptent dans
toutes les mesures sauf `options`.

Aucune donnée personnelle n'est renvoyée : le client n'est connu que par son identifiant,
qui sert uniquement à compter les clients distincts.
