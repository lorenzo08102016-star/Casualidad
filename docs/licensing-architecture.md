# Architecture future des licences Casualidad

**Statut : conception uniquement — aucun paiement, compte client ou contrôle de licence n'est actif.**

## Objectif

Préparer le passage éventuel de la bêta gratuite à deux modes d'achat :

- abonnement Pro mensuel ou annuel ;
- licence Pro à vie (paiement unique).

Pendant la bêta actuelle, Casualidad reste gratuit et le site ne propose ni panier, ni checkout, ni collecte de données de paiement.

## Architecture proposée

1. **Site public** — GitHub Pages pour la vitrine, les téléchargements et la documentation pendant la bêta.
2. **Comptes utilisateurs (plus tard)** — fournisseur d'authentification géré, avec vérification d'adresse e-mail et sessions sécurisées.
3. **API de licences (plus tard)** — Cloudflare Workers, avec endpoints d'activation, de vérification, de désactivation et de consultation des appareils.
4. **Base de données (plus tard)** — Cloudflare D1 pour utilisateurs, licences, appareils et événements d'audit.
5. **Paiements (plus tard, non configurés)** — Stripe Checkout et portail client uniquement après décision explicite d'ouvrir la vente. Les secrets Stripe ne seront jamais intégrés au site statique ou à l'application.
6. **Application Windows** — le client demande un droit d'utilisation à l'API et vérifie localement un jeton signé par le serveur.

## Plans envisagés

| Plan | Durée | Limite d'appareils indicative |
|---|---|---:|
| Free Beta | Pendant la bêta | Pas de compte obligatoire |
| Pro mensuel | 1 mois, renouvellement | 2 appareils |
| Pro annuel | 1 an, renouvellement | 2 appareils |
| Pro à vie | Sans échéance | 2 appareils |

Les prix, durées définitives et limites restent à décider. Une licence à vie signifie une durée d'accès sans échéance au produit défini dans les conditions de vente ; elle ne doit pas promettre des mises à jour ou services hébergés illimités sans préciser ce qui est inclus.

## Modèle de données proposé

### users
- id (UUID)
- auth_provider_user_id (unique)
- email
- created_at
- deleted_at

### licenses
- id (UUID)
- user_id
- key_hash (empreinte de la clé ; ne jamais stocker la clé en clair)
- plan (free, pro_monthly, pro_yearly, pro_lifetime)
- status (active, past_due, expired, revoked)
- starts_at
- expires_at (null pour une licence à vie)
- max_devices
- payment_provider_reference (nullable, futur seulement)
- created_at
- updated_at

### device_activations
- id (UUID)
- license_id
- device_id_hash
- device_label (facultatif)
- activated_at
- last_seen_at
- deactivated_at

### license_events
- id (UUID)
- license_id
- event_type
- event_details_json
- created_at

## Flux d'activation prévu

1. L'utilisateur se connecte dans Casualidad.
2. Il saisit sa clé ou choisit une licence associée à son compte.
3. L'application génère un identifiant d'installation aléatoire et le conserve localement dans le stockage protégé Windows.
4. L'API vérifie le statut de la licence et la limite d'appareils.
5. L'API renvoie un jeton d'activation signé, associé à cette installation et doté d'une durée de validité limitée.
6. L'application vérifie la signature avec une clé publique embarquée. La clé privée reste exclusivement côté serveur.
7. À la désactivation, le serveur libère l'activation et invalide le jeton lors de la prochaine vérification.

## Sécurité et confidentialité

- Ne jamais inclure de clé secrète, clé Stripe, clé privée de signature ou mot de passe dans le dépôt Git.
- Ne jamais stocker une clé de licence en clair : générer une clé aléatoire à forte entropie et conserver uniquement son empreinte.
- Ne pas utiliser d'empreinte matérielle intrusive. Utiliser un identifiant d'installation aléatoire, révocable et documenté.
- Limiter les tentatives d'activation et vérifier les droits côté serveur.
- Signer les jetons côté serveur ; l'application ne doit contenir que la clé publique de vérification.
- Prévoir export et suppression des données personnelles, politique de confidentialité, conditions de vente, factures et traitement des demandes de support avant l'ouverture commerciale.

## Ce qui reste volontairement inactif

- pas de Stripe configuré ;
- pas de produits ni de prix publiés ;
- pas de comptes clients ;
- pas de clés de licence émises ;
- pas de blocage de Casualidad selon une licence ;
- pas de collecte de données de paiement.

## Étapes futures

1. Valider la bêta et les conditions d'utilisation du jeu cible.
2. Décider les fonctions Free et Pro.
3. Choisir et configurer le fournisseur d'authentification.
4. Déployer l'API et les tables D1.
5. Implémenter l'activation dans l'application.
6. Tester les renouvellements, expirations, révocations et transferts d'appareils.
7. Faire vérifier les obligations légales françaises et européennes avant d'ouvrir les paiements.
8. Activer les paiements uniquement sur décision du propriétaire du projet.
