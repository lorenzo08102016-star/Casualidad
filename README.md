# CASUALIDAD

Application Windows native en C# / WPF pour accompagner Seafight.

## Watchdog Seafight

Casualidad distingue deux fenêtres choisies par l'utilisateur :

- la fenêtre carte à surveiller ;
- la page Seafight avec le bouton Jouer, à protéger.

La surveillance interroge la réactivité de la fenêtre carte toutes les 2 secondes. Après trois contrôles consécutifs de non-réponse, la récupération automatique (si activée) :

1. revalide les identifiants des deux fenêtres et des deux processus ;
2. envoie WM_CLOSE uniquement à la fenêtre carte ;
3. si le processus de la carte ne se ferme pas, termine uniquement le PID Seafight sélectionné après avoir vérifié que le PID de la page Jouer est différent et toujours présent ;
4. active la page Jouer, clique à la position relative configurée, puis restaure la position antérieure du pointeur ;
5. attend jusqu'à 60 secondes la réapparition d'une nouvelle fenêtre carte ;
6. met à jour la sélection et reprend la surveillance.

Casualidad n'utilise pas de commande globale pour arrêter tous les processus Seafight. Si l'identité des fenêtres ne peut pas être vérifiée, la récupération s'arrête au lieu de fermer un autre processus.

Le clic de reconnexion utilise actuellement la position relative X=64 %, Y=10,5 % de la fenêtre page Jouer, correspondant au réglage qui a été vérifié lors des tests de position précédents. Si la mise en page du client change, ce point devra être réajusté.

La détection de blocage repose sur le signal Windows `IsHungAppWindow`. Elle ne détecte pas tous les types de gels graphiques ou de problèmes réseau.

## Mises à jour

Les versions sont publiées dans l'onglet **Releases** de ce dépôt.

- `Casualidad-win-x64.zip` est le package de mise à jour ; il ne contient pas l'Updater stable déjà installé.
- `Casualidad-Installer-win-x64.zip` est le package complet pour une nouvelle installation.
- `Casualidad-win-x64.zip.sha256` permet de vérifier l'intégrité du package de mise à jour.

L'application vérifie la dernière release GitHub, contrôle l'empreinte SHA-256, lance l'Updater déjà installé, puis redémarre après remplacement des fichiers.

## Publication

1. Ouvrir **Actions**.
2. Choisir **Publish Casualidad**.
3. Cliquer sur **Run workflow**.
4. Entrer la version, par exemple `0.7.0`.
5. Lancer le workflow.


## Site public — Casualidad Software

Le site vitrine est dans le dossier `site/` et sera publié avec GitHub Pages :

https://lorenzo08102016-star.github.io/Casualidad/

Le bouton de téléchargement récupère le package complet `Casualidad-Installer-win-x64.zip` de la dernière release publique. Le site présente actuellement une bêta gratuite : aucun paiement, abonnement, compte client ou checkout n'est actif.

## Projet futur de licences

La conception non déployée est conservée dans :

- `docs/licensing-architecture.md`
- `docs/licensing-schema.sql`

Ces documents préparent éventuellement une formule Pro par abonnement et une licence à vie. Ils ne mettent en place aucune vente ni contrôle de licence.
