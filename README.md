# CASUALIDAD

Application Windows native en C# / WPF pour accompagner Seafight.

## Dépôt et versions

Les sources de l'application sont conservées dans ce dépôt :

https://github.com/lorenzo08102016-star/Casualidad

Les versions Windows sont publiées dans l'onglet **Releases**.

Casualidad interroge l'API publique GitHub Releases pour trouver la dernière version. Chaque release doit contenir :

- `Casualidad-win-x64.zip` : les fichiers publiés Windows x64 ;
- `Casualidad-win-x64.zip.sha256` : l'empreinte SHA-256 de cette archive.

Avant l'installation, l'application et son updater vérifient l'empreinte SHA-256. L'updater attend la fermeture de Casualidad, remplace les fichiers dans le dossier d'installation puis relance l'application.

## Publication d'une version

1. Ouvrir l'onglet **Actions**.
2. Sélectionner **Publish Casualidad**.
3. Cliquer sur **Run workflow**.
4. Entrer la version sans le préfixe `v`, par exemple `0.5.0`.
5. Lancer le workflow.

Le workflow installe .NET 10 LTS, compile l'application et l'updater sur Windows, construit l'archive et publie la release.

## Première migration

La version 0.4 installée précédemment ne connaît pas encore l'API GitHub Releases. Elle doit être remplacée une fois par la première build 0.5 via `INSTALLER_CASUALIDAD.bat`. Les versions suivantes pourront être proposées directement dans l'application.

## Build local

Sur Windows avec le SDK .NET 10 :

```bat
Build-Casualidad.bat
```

Le fichier source de l'icône est conservé sous forme Base64 dans `Assets/Casualidad.ico.base64` ; le script de restauration recrée le fichier ICO avant la compilation.
