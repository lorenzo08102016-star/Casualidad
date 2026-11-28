# CASUALIDAD

Application Windows native en C# / WPF pour accompagner Seafight.

## Mises à jour

Les versions sont publiées dans l'onglet **Releases** de ce dépôt.

Chaque release contient deux packages :

- `Casualidad-win-x64.zip` : package de mise à jour de l'application. Il **n'inclut pas** `Casualidad.Updater.exe`, afin que les installations existantes conservent le même updater entre les versions.
- `Casualidad-Installer-win-x64.zip` : package complet pour une nouvelle installation, avec l'application, l'updater et le script d'installation.
- `Casualidad-win-x64.zip.sha256` : empreinte SHA-256 du package de mise à jour.

L'application vérifie la dernière release GitHub. Avant installation, elle contrôle l'empreinte SHA-256, puis lance l'updater déjà installé depuis son emplacement permanent. L'updater attend la fermeture de Casualidad, remplace les fichiers de l'application et la relance. Les mises à jour normales ne remplacent donc plus l'exécutable de l'updater.

## Publication

1. Ouvrir l'onglet **Actions**.
2. Sélectionner **Publish Casualidad**.
3. Cliquer sur **Run workflow**.
4. Entrer la version sans le préfixe `v`, par exemple `0.6.2`.
5. Lancer le workflow.

Le workflow compile l'application et prépare séparément le package de mise à jour et le package d'installation complète.

## Note antivirus

L'updater est un exécutable Windows personnalisé. Le fait de le conserver entre les versions évite de distribuer un nouveau binaire d'updater à chaque mise à jour, mais ne garantit pas qu'un antivirus ne l'analysera plus. Une signature numérique cohérente et une soumission d'éventuel faux positif au fournisseur antivirus restent les meilleures voies pour établir la confiance.

## Build local

Sur Windows avec le SDK .NET 10 :

```bat
Build-Casualidad.bat
```
