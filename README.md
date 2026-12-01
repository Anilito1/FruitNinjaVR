# Fruit Ninja VR (ST2VAAS 2026-2027)

Rendu d'Anil BRAUN, majeure T2IA, S9. Mini-projet VR inspiré de Fruit Ninja : le joueur tranche des
fruits avec deux katanas, évite les bombes, sur PC VR (Meta Horizon Link) et Meta Quest 3 autonome.
Travail réalisé avec Junghoon KIM ; les tests au casque et les builds ont été exécutés sur son PC et
son Quest 3 (relevés J. KIM). Projet de référence du binôme : https://github.com/Ethervel/FruitNinjaVR
(lecture seule).

## Branches et tags

| Réf | Contenu |
|---|---|
| `main` | version S7 d'origine (ST2OOS 2025-2026), point de départ du projet, tag `s7-initial` |
| `part1` | Part 1 : organisation, fruit bonus, effets PCVR/Quest, builds Windows + APK, tag `part1-remise` |
| `part2` | Part 2 : object pooling, Addressables, variante Quest du katana, bench et mesures, tag `part2-remise` |

Les rapports PDF sont remis hors dépôt (décision du binôme) ; la branche `part2` contient le code,
les configurations Addressables, les variantes et les mesures brutes (`docs/part2/`).

## Ouvrir le projet

- **Git LFS requis** : les assets binaires (modèles, textures dont la skybox `.exr` de 70 Mo,
  audio, polices) sont suivis par LFS (`.gitattributes`). Installer [git-lfs](https://git-lfs.com)
  puis `git lfs install` avant de cloner, ou `git lfs pull` après un clone sans LFS.
- Unity **6000.0.56f1** (version exacte). Modules : Windows Build Support (IL2CPP) pour le PCVR,
  Android Build Support (SDK, NDK, OpenJDK) pour le Quest.
- Versionnés : `Assets` (avec les `.meta`), `Packages`, `ProjectSettings`. `Library` et `Builds`
  sont régénérés par Unity.
- URP 17.0.4, OpenXR 1.15.1, XR Interaction Toolkit 3.0.8, XR Plugin Management 4.5.2,
  Input System 1.14.2 (Active Input Handling = Input System Package), Addressables 2.10.3 (part2).

## Scène de démarrage

`Assets/Scenes/FruitNinjaVR_Main.unity`, seule scène du build (index 0).
`Assets/Scenes/Tests/SlicerTestScene.unity` est une scène de test hors build.

## Lancer le jeu

- **Éditeur (PCVR)** : Quest relié par Link, Meta Horizon Link comme runtime OpenXR, cible Windows, Play.
- **Build Windows** : `Tools > Fruit Ninja > Build Windows PCVR` (sortie `Builds/Windows/`), lancer
  `FruitNinjaVR.exe` avec le casque relié par Link.
- **Build Quest** : `Tools > Fruit Ninja > Build Quest (APK)` (sortie `Builds/Quest/`),
  `adb install -r FruitNinjaVR_Quest.apk`, lancer depuis Bibliothèque > Sources inconnues, câble débranché.
- Le PATH Windows doit contenir `C:\Windows\System32`, sinon le build Android échoue
  (« Failed to update Android SDK »).

## Part 2 : pooling, Addressables, mesures

- **Pools** (`Assets/Scripts/Core/`) : un pool par prefab (8 fruits × 4, bonus × 2, bombe × 4,
  jus × 8, explosion × 4, morceaux × 24). Réinitialisation complète à la réactivation
  (`GameObjectPool.Get`), retour au pool à la place de `Destroy`, destruction finale à l'arrêt
  (`DestroyAll`). Plus aucun `Instantiate`/`Destroy` en jeu : 74 créations = stocks, 423 réutilisations
  sur le bench PC (322 au Quest).
- **Addressables** : groupes `FX_PCVR` / `FX_Quest`, mêmes adresses (`FX_FruitJuice`,
  `FX_BombExplosion`, `Katana`), handles gardés tant que des clones existent, repli sur références
  directes en cas d'échec (`AssetLoader`). Katana en deux variantes : PCVR 1275 sommets / 7 matériaux,
  Quest 132 sommets / 1 matériau Simple Lit (`KatanaVariantApplier`).
- **Générer le contenu Addressables** (obligatoire avant un build player) :
  1. `Tools > Fruit Ninja > Configurer Addressables (Part 2)` (groupes, adresses, profils) ;
  2. `Tools > Fruit Ninja > Contenu Addressables PCVR` (cible Windows) ou `Contenu Addressables Quest`
     (cible Android) : active le profil, n'inclut que le groupe de la plateforme, construit les bundles
     dans `Assets/StreamingAssets/aa/<plateforme>/` ;
  3. build player correspondant (menu ci-dessus). Le contenu `aa/` n'est pas versionné : il se régénère.
- **Bench déterministe** (`Assets/Scripts/Debug/BenchMode.cs`, seed 12345, Normal, 3 parties,
  coupes simulées toutes les 0,35 s, bombe ×3 après 15 s, 2 retours menu) :
  - PC : `FruitNinjaVR.exe -batchmode -nographics -bench -benchParts 3 -benchDuration 90 -benchSeed 12345`
  - Quest : `adb shell am start -n com.AnilBraun.FruitNinjaVR/com.unity3d.player.UnityPlayerGameActivity -e bench 1`
    (extras d'intent ; le casque doit être porté pendant le run, sinon le capteur de proximité endort l'app).
  - Sorties : `bench-summary.json`, `frames.csv`, `summary.csv` (à côté du JSON sur PC,
    `files/bench/` sur Quest, récupérables par `run-as` en build Development).
  - Échec de chargement simulé : `-benchFailAssets` (PC) ou `-e benchFailAssets 1` (Quest).
- **Mesures et logs** (relevés J. KIM, session casque du 25/11/2026) : `docs/part2/mesures-avant/`,
  `mesures-apres/` (PC), `mesures-avant-quest/`, `mesures-apres-quest/` (Quest),
  `docs/part2/captures-profiler/` (graphiques tracés depuis ProfilerRecorder, pas des captures
  d'écran du Profiler), `docs/part2/addressables.md` (groupes, cycle de vie, incident résolu).

Résultats clés : PC, allocations GC 242,6 → 224,9 Mo, 424 → 74 Instantiate, 0 Destroy en jeu ;
Quest (72 Hz), GC −16 % par coupe, mémoire stable après pré-allocation des stocks (+49 Mo au
démarrage, +1 Mo sur les 2000 dernières frames). Détail et réserves : rapport PDF.

## Contrôles et règles

| Action | Contrôle |
|---|---|
| Viser un bouton de menu | rayon du contrôleur droit |
| Valider | gâchette droite |
| Couper | mouvement rapide d'un katana à travers le fruit |
| Bombe | à éviter : −25 points et −1 vie par touche, explosion à la 3e |

Partie de 120 s ou fin sur 0 vie ; fruit +10, combo (3 fruits en 2 s) +50, bonus (pomme dorée) +50 ;
difficultés Facile (5 vies) à Extrême (1 vie) ; meilleur score en PlayerPrefs.