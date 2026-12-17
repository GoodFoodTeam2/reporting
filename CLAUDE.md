# CLAUDE.md

Contexte pour les assistants de code travaillant sur ce dépôt.

## Projet

Microservice **Reporting Data** de GoodFood (C# / .NET 10, ASP.NET Core, base NoSQL,
événements RabbitMQ). Rôle (cahier des charges) : analyse et restitution des données —
statistiques sur les commandes, paiements et livraisons, aide à la décision basée sur les
ventes et les préférences clients, vues spécifiques aux franchisés.

En bref :

- Le service **consomme** les événements publiés sur l'exchange commun `goodfood.events`
  (Commande, Livraison…) et construit ses propres vues de lecture. Il n'interroge jamais
  directement la base d'un autre service.
- Conventions du bus et contrat de chaque événement : catalogue d'événements commun du dépôt
  `gateway` (`docs/EVENTS.md`, SCRUM-110) ; usage par le Reporting :
  [docs/EVENTS.md](docs/EVENTS.md). Toute évolution d'un événement se décrit d'abord dans le
  catalogue commun (PR sur `gateway`).
- Clients via l'API Gateway (Kong) uniquement ; comptes et rôles gérés par le service Auth.
  Données sensibles (statistiques franchisés) : contrôler les droits sur chaque route.

## Règles de travail

- Gitflow strict (voir [CONTRIBUTING.md](CONTRIBUTING.md)) : partir de `develop`, créer `feature/<sujet>`, ouvrir une PR vers
  `develop`. Ne jamais commiter sur `main` ou `develop`.
- Commits au format Conventional Commits, en français, avec la référence Jira
  (ex. `feat(ventes): exposer le chiffre d'affaires par restaurant (SCRUM-xxx)`).
- Documentation et messages en français ; code (identifiants) en anglais.
- Avant de proposer une PR, lancer les mêmes vérifications que la CI
  (`.github/workflows/workflow.yml`) :

  ```bash
  dotnet format --verify-no-changes
  dotnet build --configuration Release -warnaserror
  dotnet test
  ```

## Méthodologie

- **Toute fonctionnalité arrive avec ses tests**, dans la même PR : tests unitaires de la
  logique métier (calculs, agrégations, cas d'erreur compris) et test d'intégration pour
  chaque route ou consommateur d'événement ajouté. Tout correctif de bug commence par un
  test qui reproduit le bug.
- **Une fonctionnalité n'est jamais présentée comme terminée tant que les tests ne passent
  pas.** Lancer réellement les vérifications et en lire le résultat ; si un test échoue ou ne
  peut pas être lancé, le dire explicitement avec la sortie.
- Ne jamais désactiver, ignorer (`Skip`), affaiblir ou supprimer un test, ni masquer un
  avertissement (`#pragma warning disable`, `NoWarn`) pour faire passer la CI.
- Définition de « terminé » : code écrit, tests ajoutés et verts, format et build sans
  avertissement, documentation (`README.md`, commentaires XML `///` des API publiques) à jour.
- Avancer par petites étapes : une branche = un sujet. Une story de 8 points ou plus est
  redécoupée (règle de l'équipe).
- Avant de coder un échange avec un autre service, vérifier le contrat convenu ; s'il
  n'existe pas, le proposer et le documenter plutôt que de l'inventer.
- En cas de doute sur une règle métier, poser la question plutôt que de supposer.

## Conventions de code

- `Nullable` activé, `TreatWarningsAsErrors`, analyseurs .NET activés.
- Audit NuGet des dépendances (directes et transitives, toute gravité) : `dotnet restore`
  échoue sur un paquet vulnérable (`Directory.Build.props`). Corriger la version, ne jamais
  désactiver l'audit ni ignorer l'avertissement pour faire passer la CI.
- Un dossier par domaine métier, qui sépare routes HTTP, logique métier et accès aux données.
- Injection de dépendances ASP.NET Core ; pas d'état statique mutable.
- Configuration par variables d'environnement uniquement, liée à des classes d'options
  typées et validées au démarrage. Aucun secret dans le dépôt (`.env` ignoré).
- Logs structurés (JSON), sans données personnelles.
- Toute route est documentée dans la spécification OpenAPI (`/docs`).
- Erreurs des routes au format des services NestJS (`statusCode`, `message`, `error`).
- Logique métier en fonctions pures recevant l'heure courante (`TimeProvider`), pour des
  tests déterministes.

## Données et événements

- Base dédiée au service. Identifiants en UUID v7, champs en `camelCase`, horodatages UTC,
  montants en centimes (entiers), comme dans les autres services.
- Traitements d'événements **idempotents** (livraison « au moins une fois ») : dédoublonner
  par `id` d'événement. Un message n'est acquitté qu'une fois traité ; message invalide →
  file d'erreurs ; dépendance indisponible → nouvel essai, jamais de perte.
- API REST versionnée (`/v1/...`), exposée uniquement via Kong.
