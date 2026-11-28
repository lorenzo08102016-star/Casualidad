# Casualidad Software — site public

Site statique en HTML, CSS et JavaScript natifs. Aucun framework ni service de paiement.

## Contenu

- Page d'accueil et présentation de Casualidad.
- Fonctionnalités et avertissement bêta.
- Bouton de téléchargement connecté à la dernière GitHub Release publique, avec le package complet d'installation.
- FAQ et lien vers le dépôt.
- Aucune inscription, vente, commande ou collecte de paiement.

## Publication

Le workflow .github/workflows/deploy-site.yml publie le contenu de ce dossier sur GitHub Pages à chaque mise à jour de site/**.

Dans GitHub :
1. Ouvrir Settings → Pages.
2. Dans Build and deployment, sélectionner **GitHub Actions** comme Source.
3. Attendre la fin du workflow **Deploy Casualidad Software site**.

URL du projet attendue :
https://lorenzo08102016-star.github.io/Casualidad/

Le lien peut rester indisponible tant que GitHub Pages n'a pas été activé dans les paramètres du dépôt.

## Version et téléchargement

Le fichier app.js appelle l'API publique GitHub Releases pour récupérer la dernière version et l'URL de l'installateur Windows complet. Si l'API n'est pas disponible, le bouton renvoie vers la page générale des releases.

## Futur système de licences

La conception est dans docs/licensing-architecture.md et le schéma SQL non déployé dans docs/licensing-schema.sql. Rien de commercial n'est actif.
