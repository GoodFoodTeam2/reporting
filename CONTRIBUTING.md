# Contribuer au microservice Reporting

## Gitflow

Le dépôt suit le modèle **Gitflow**.

| Branche       | Créée depuis | Fusionnée dans      | Rôle                                         |
| ------------- | ------------ | ------------------- | -------------------------------------------- |
| `main`        | —            | —                   | Code en production. Chaque merge = une version taguée |
| `develop`     | `main`       | —                   | Intégration continue du développement        |
| `feature/*`   | `develop`    | `develop`           | Nouvelle fonctionnalité ou chantier technique |
| `release/*`   | `develop`    | `main` et `develop` | Préparation d'une version (stabilisation)    |
| `hotfix/*`    | `main`       | `main` et `develop` | Correctif urgent en production               |

Règles :

- On ne pousse **jamais** directement sur `main` ni sur `develop` : tout passe par une Pull Request.
- Une branche `feature/*` traite un seul sujet et reste courte.
- Nommage : `feature/<sujet-court>`, `release/<x.y.z>`, `hotfix/<sujet-court>`
  (ex. `feature/statistiques-ventes`, `release/0.1.0`, `hotfix/calcul-chiffre-affaires`).
- Les versions suivent [SemVer](https://semver.org/lang/fr/) et sont taguées sur `main` (`v0.1.0`).
  La version du `.csproj` (`<Version>`) est mise à jour dans la branche `release/*`.

### Exemple : nouvelle fonctionnalité

```bash
git switch develop
git pull
git switch -c feature/statistiques-ventes
# ... commits ...
git push -u origin feature/statistiques-ventes
# puis ouvrir une PR feature/statistiques-ventes -> develop
```

## Messages de commit

Format [Conventional Commits](https://www.conventionalcommits.org/fr/) :

```
<type>(<portée optionnelle>): <description courte à l'impératif>
```

Types : `feat`, `fix`, `docs`, `chore`, `refactor`, `test`, `ci`, `build`, `perf`.

Exemples : `feat(ventes): exposer le chiffre d'affaires par restaurant`,
`fix: ignorer un événement de commande déjà comptabilisé`.

## Tests

- Toute fonctionnalité arrive avec ses tests dans la même PR : tests unitaires de la logique
  métier (calculs, agrégations) et tests d'intégration pour les routes et les consommateurs
  d'événements.
- Tout correctif de bug commence par un test qui reproduit le bug.
- Une PR n'est pas prête tant que les tests ne passent pas. On ne désactive pas un test
  (`Skip`) et on ne masque pas d'avertissement (`#pragma warning disable`, `NoWarn`) pour
  faire passer la CI.

## Pull Requests

Avant d'ouvrir une PR :

```bash
dotnet format --verify-no-changes
dotnet build --configuration Release -warnaserror
dotnet test
```

`dotnet format` corrige le formatage automatiquement.

La CI GitHub Actions (`.github/workflows/workflow.yml`) rejoue le formatage, le build et les
tests sur chaque push vers `develop` ou `main` et sur chaque PR vers ces branches.
Une PR doit décrire **quoi** et **pourquoi**, et indiquer comment la tester.
