[← Retour à l'accueil](index.md) · [Dépôt GitHub](https://github.com/JustVNRR/auralizer)

# Guide utilisateur — Auralizer

Ce guide décrit l'interface du studio, les modes de caméra, les raccourcis clavier/souris et les principaux workflows d'écoute binaurale dans **Auralizer**.

---

## 1. Prise en main rapide

1. **Installez ou lancez l'application** : téléchargez l'installeur Windows `Auralizer-win-Setup.exe` (ou la version portable `.zip`) depuis les [GitHub Releases](https://github.com/JustVNRR/auralizer/releases), puis ouvrez **Auralizer** (`Auralizer.UI.exe`) : elle démarre directement dans la **Scène sonore 3D** en vue **1re personne**.
2. **Choisissez votre salle** dans le sélecteur de la barre d'outils supérieure (ex. `Musikverein`, `Pleyel`, `Studio`) ainsi que le périphérique de sortie audio **WASAPI**.
3. **Chargez un concert ou une source** dans le sélecteur unifié en haut du panneau droit, puis cliquez sur le bouton **Charger** *(un curseur sablier et une barre de progression indiquent le chargement asynchrone)*.
4. **Déplacez-vous librement** dans la salle au clavier (`Z`/`Q`/`S`/`D` ou flèches) ou à la souris, et utilisez `Espace` pour mettre en pause ou reprendre la lecture.

> **Mises à jour automatiques (Velopack)** : si vous utilisez la version installée via `Auralizer-win-Setup.exe`, l'application vérifie et télécharge silencieusement les nouvelles versions en arrière-plan depuis les GitHub Releases. Lorsqu'une mise à jour est prête, un bouton **`Mettre à jour v...`** apparaît en pied de fenêtre pour redémarrer et l'installer quand vous le souhaitez.

---

## 2. Vue d'ensemble de l'interface

| Zone | Rôle |
| :--- | :--- |
| **Rail latéral gauche** | Basculer entre le thème sombre/clair, passer en **plein écran immersif (`F11`)**, naviguer entre les 4 sections (**Scène sonore**, **Salles**, **Sources** et **Auditeurs**), et consulter la version active en bas du rail (également affichée dans la barre de titre). |
| **Barre d'outils supérieure** | Ouvrir / sauvegarder une scène (`Ctrl+O` / `Ctrl+S`), choisir la salle d'écoute, activer/couper la réverbération, sélectionner le plugin/mode (`Hybrid`, `Parametric`, `Convolution`, `FDN Light`), ajuster le niveau *wet*, choisir la sortie WASAPI, activer/couper le moteur audio ou l'**Auto-dégradation DSP**, et piloter la vue (`V`, `R`, `M`). |
| **Viewport 3D & HUD** | Rendu OpenGL temps réel de la salle et des pupitres orientés vers le public, avatar binaural en vue Orbite, étiquettes 3D et encart HUD translucide en haut à gauche (salle active, position `(X, Y, Z)`, cap `Yaw`, aide rapide). |
| **Inspecteur droit** | Sélecteur unifié Concert / Source anéchoïque, boutons **Charger** et **Décharger toutes les sources**, liste des pupitres avec contrôles individuels, et éditeur fin `(X, Y, Z)` + **Gain (dB)** du pupitre sélectionné. |
| **Barre de transport & pied de fenêtre** | Lecture/Pause (`Espace`), Arrêt, Export WAV binaural, curseur *Seek* global, barre de progression du chargement ; en pied de fenêtre, alertes DSP, bouton éventuel **`Mettre à jour v...`**, auditeur actif, salle active, **RT60** estimé à 1 kHz, charge **DSP**, CPU **Réverb** et nombre de **Rayons**. |

---

## 3. Navigation 3D, caméras et raccourcis

### Modes de vue et plein écran immersif

* **1re personne (par défaut)** : vous entendez exactement depuis la position et l'orientation de la caméra ; chaque déplacement modifie la scène acoustique en temps réel.
* **Orbite (`V`)** : caméra 3ᵉ personne en surplomb centrée sur l'auditeur, reculée automatiquement à **80 %** de la distance maximale possible tout en restant à l'intérieur des limites de la salle.
* **Plein écran immersif (`F11` / `Échap`)** : masque le rail latéral, les barres d'outils, l'inspecteur droit et la télémétrie pour afficher uniquement le viewport 3D bord à bord et son encart HUD. S'il est activé depuis un autre onglet, l'application bascule automatiquement vers la **Scène sonore**.

### Raccourcis globaux et studio

| Action | Raccourci |
| :--- | :--- |
| Activer / quitter le mode plein écran immersif | `F11` |
| Quitter le mode plein écran immersif | `Échap` (`Escape`) |
| Ouvrir une scène (`.auralscene.json`) | `Ctrl + O` |
| Sauvegarder la scène (`.auralscene.json`) | `Ctrl + S` |
| Lecture / Pause du concert | `Espace` (`Space`) |
| Basculer le point de vue (`1re personne` ↔ `Orbite`) | `V` |
| Recentrer la caméra sur la salle | `R` |
| Basculer Maquette visuelle ↔ Maquette acoustique (Embree) | `M` |

### Navigation et manipulation 3D (clavier et souris)

| Action | Contrôle |
| :--- | :--- |
| Avancer / Reculer / Gauche / Droite (`1re pers.` / cible `Orbite`) | `↑`/`↓`/`←`/`→` ou `Z`/`Q`/`S`/`D` ou `W`/`A`/`S`/`D` |
| Avancer / Reculer (`1re pers.`) · Zoomer / Dézoomer (`Orbite`) | **Molette souris** |
| Monter / Descendre en altitude | **Clic droit maintenu + Molette**, ou `Maj + ↑`/`↓`, ou `E`/`C` |
| Accélérer le déplacement (×2,5) | `Maj` (`Shift`) |
| Tourner la tête (`1re pers.`) / Orbiter autour de l'auditeur (`Orbite`) | **Clic gauche ou droit + glisser**, ou `Ctrl + ←`/`→`/`↑`/`↓` |
| Panoramique de la cible (mode `Orbite`) | **Clic milieu + glisser** |
| Sélectionner / déplacer une source au sol ou sur un axe `(X, Y, Z)` | **Clic gauche** sur une source puis glisser sur le plan ou le gizmo |
| Supprimer la source sélectionnée | `Suppr` (`Delete`) |

---

## 4. Concerts multipistes, sources et mixage

* **Catalogue unifié** : sélectionnez un concert **PHENICX** (`Mozart` 10 pistes, `Beethoven` 20 pistes, `Mahler` 30 pistes, `Bruckner` 39 pistes) ou une source anéchoïque individuelle.
* **Placement scénique** : lors du chargement d'un concert, les pupitres sont disposés automatiquement en arc symphonique sur la scène détectée (`RoomStageResolver`), orientés face au public.
* **Contrôles par pupitre** : chaque ligne de la liste **Pupitres** propose lecture/pause individuelle (`▶/⏸`), muet (**M**), solo (**S**), lecture en boucle, affichage/masquage de son étiquette 3D et suppression (**✕**).
* **Réglages fins** : en bas de l'inspecteur droit, ajustez manuellement les coordonnées `X`, `Y`, `Z` (en mètres) et le gain (`-48 dB` à `+12 dB`) de la source sélectionnée.

### Télécharger et importer des fichiers anéchoïques libres

Les fichiers audio anéchoïques (`.wav`) ne sont pas versionnés dans le dépôt Git (`data/` est ignoré). Pour récupérer des enregistrements multipistes libres d'orchestre symphonique (notamment les œuvres *Mozart*, *Beethoven*, *Mahler* et *Bruckner* utilisées dans les concerts **PHENICX**) :

* **Aalto University — Anechoic Orchestral Recordings** *(usage académique / recherche)* : <https://research.cs.aalto.fi/acoustics/virtual-acoustics/research/acoustic-measurement-and-analysis/85-anechoic-recordings.html>
* **PHENICX-Anechoic (Zenodo)** *(jeu de données et annotations associées à la base d'orchestre Aalto)* : <https://zenodo.org/records/840025>

Pour les intégrer dans votre catalogue local :

* **Depuis l'interface (recommandé)** : ouvrez l'onglet **Sources** puis cliquez sur **`+ Concert (.zip)`** pour extraire et indexer directement une archive complète (ex. `PHENICX-Anechoic_1.zip`), ou sur **`+ WAV`** pour ajouter une piste individuelle.
* **Par copie manuelle** : déposez vos `.wav` (en racine ou dans des sous-dossiers par œuvre) ou vos archives `.zip` dans `data/anechoics/` (`%LocalAppData%\Auralizer\data\anechoics\` en version installée) — ils sont scannés et indexés automatiquement au démarrage.

---

## 5. Salles 3D, réverbération et maquette acoustique

* **Salles seedées & import `.glb`** : 5 salles embarquées dans `assets/rooms/` et seedées automatiquement au démarrage (`Amphitheater`, `BeauxArts`, `Elmia`, `Musikverein`, `Pleyel`), chacune dotée de sa maquette acoustique (`<Salle>.glb`), de sa maquette architecturale visuelle (`<Salle>_visual.glb`) et du catalogue des 69 matériaux (`materials.glb`). Vous pouvez également importer vos propres modèles glTF 2.0 dans l'onglet **Salles**.
* **Vue acoustique (`M`)** : bascule sur le maillage acoustique Embree coloré selon le coefficient d'absorption moyen `α` (`< 0,10`, `0,10–0,25`, `0,25–0,50`, `≥ 0,50`) avec arêtes de surface.
* **Coupure hors salle** : si l'auditeur sort de l'enveloppe de la salle, le champ direct et la réverbération sont automatiquement coupés jusqu'à son retour à l'intérieur.
* **Plugins et garde-fou DSP** : choisissez à chaud entre `Steam Audio` (`Hybrid`, `Parametric`, `Convolution`) et `FDN Light` (Sabine/Eyring + FDN 8 canaux). Avec l'**Auto-dégradation** active, `DspLoadGuard` allège automatiquement les paramètres au-delà de 75 % de charge DSP.

### Modélisation en amont (Blender → `.glb`)

Auralizer n'intègre pas de modeleur 3D : les maquettes visuelles, maquettes acoustiques et modèles 3D de sources destinés à la base locale doivent être conçus en amont dans un modeleur externe tel que **Blender**, puis exportés au format **glTF 2.0 binaire (`.glb`)**.

* **Export & repère** : exportez en `.glb` avec l'échelle métrique (`1 unité = 1 m`) et le repère main droite **+Y Up** (réglage par défaut de l'exportateur glTF 2.0 de Blender).
* **Maquette acoustique** : privilégiez une géométrie simplifiée à faces planes et un **volume fermé / étanche** (calcul du volume, *ray tracing* Embree et détection de sortie hors salle). Assignez les matériaux acoustiques via la *Custom Property* entière `material_id` sur l'objet (nœud) ou sur le matériau glTF, en cochant **Include → Custom Properties** lors de l'export Blender (à défaut, le matériau `id = 1` est appliqué).
* **Maquette visuelle** : conservez exactement le même repère et les mêmes dimensions que la maquette acoustique afin que les deux modèles coïncident lors de la bascule (`M`). La coloration provient du catalogue si `material_id` est défini, sinon de la couleur `BaseColor` du matériau PBR (`Principled BSDF`) ou d'une palette par défaut (les textures bitmaps / UV ne sont pas chargées). Un même fichier `.glb` peut aussi être utilisé à la fois comme modèle visuel et comme modèle acoustique.
* **Catalogue matériaux (`materials.glb`)** : peut également être généré ou enrichi depuis Blender en renseignant les *Custom Properties* `material_id`, `absorption_amplitude` (tableau de 10 bandes) et `scattering_coefficient` (10 bandes) sur chaque matériau.
* **Modèles 3D de sources** : dans l'onglet **Sources**, un fichier `.glb` exporté depuis Blender peut être associé à une source audio ; il est automatiquement normalisé à `0,9 m` de hauteur et recentré à sa base.
* **Import dans la base locale** : utilisez le bouton **+ Importer** de l'onglet **Salles** pour enregistrer une nouvelle maquette (l'édition d'une salle existante ne met à jour que son nom et sa description).

---

## 6. Auditeurs et profils HRTF (`.sofa`)

Dans l'onglet **Auditeurs** :

* Créez et sélectionnez plusieurs profils d'auditeurs avec leur propre fichier **HRTF `.sofa`** : le profil par défaut **`hrtfGardnerDiff.sofa`** est embarqué dans `assets/hrtf/` et seedé automatiquement au démarrage, et vous pouvez importer vos propres fichiers `.sofa`. Les jeux **SADIE II** complémentaires sont téléchargés localement dans `data/hrtf/` (`data/` est ignoré par Git).
* Utilisez le test de localisation **`G / C / D`** (ancré sur la position courante de l'auditeur, réverbération isolée) pour vérifier l'image stéréo/binaurale.

### Télécharger des profils HRTF libres (`.sofa`)

Pour installer automatiquement les jeux HRTF **SADIE II** libres (licence *Apache-2.0*) dans `data/hrtf/` :

```powershell
powershell -ExecutionPolicy Bypass -File scripts\fetch-hrtf-assets.ps1
```

Liens directs des profils téléchargés par le script et portail de référence :

* **SADIE II — KEMAR (D1)** : <https://sofacoustics.org/data/database/sadie/D1_48K_24bit_256tap_FIR_SOFA.sofa>
* **SADIE II — Neumann KU100 (D2)** : <https://sofacoustics.org/data/database/sadie/D2_48K_24bit_256tap_FIR_SOFA.sofa>
* **Autres bases HRTF libres (SOFA Acoustics)** : <https://www.sofaconventions.org/> · <https://sofacoustics.org/data/database/>

---

## 7. Sauvegarde de scène et export WAV binaural

* **Scènes `.auralscene.json`** (`Ctrl+S` / `Ctrl+O`) : enregistrent la salle active, le contexte audio/HRTF, la position de l'auditeur ainsi que toutes les sources placées (coordonnées, gain, état de lecture, étiquettes).
* **Export Binaural WAV** (bouton flèche vers le bas dans la barre de transport) : effectue un rendu stéréo RIFF/WAVE *offline* déterministe en **48 kHz / 16 bits** sans interrompre l'écoute WASAPI en cours.

---

[← Retour à l'accueil](index.md) · [Dépôt GitHub](https://github.com/JustVNRR/auralizer)
