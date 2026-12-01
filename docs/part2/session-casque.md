# Session casque du 25/11/2026 — déroulé et constats (relevés J. KIM)

Ce document était la checklist préparée avant la session ; il est mis à jour après coup
avec ce qui a réellement été fait. Les résultats chiffrés sont dans
`mesures-avant-quest/` et `mesures-apres-quest/` (protocole.md, bench-summary.json,
summary.csv, logs VrApi et variantes) ; le protocole de lancement et de récupération
des fichiers est dans `protocole-casque.md`.

Conditions : Quest 3 (Android 14, vOS 205), câble USB, casque porté pendant les benchs
(le capteur de proximité endort l'app dès qu'il est posé, `svc power stayon true` n'y
change rien). Runs exécutés sous l'identifiant du binôme `com.JunghoonKIM.FruitNinjaVR`
(renommé ensuite en `com.AnilBraun.FruitNinjaVR` dans le dépôt).

## 1. Mesures « avant » Quest — fait

- 3 runs de bench ; les runs interrompus par la veille du casque sont écartés
  (parties tronquées), le run 3 (13/25/13 coupes) sert de référence.
- Pic système de 10 773 ms en pleine partie 2 (frame 2900) : exclu des moyennes et
  des durées « hors pic » du rapport, documenté dans `mesures-avant-quest/protocole.md`.
- Extras d'intent `-e bench 1` : fonctionnent (`[Bench] START seed=12345`), pas besoin
  de bench.flag. Activité : `UnityPlayerGameActivity` (Unity 6), pas UnityPlayerActivity.

## 2. Mesures « après » Quest — fait, avec un rebuild en cours de session

- L'APK initial avait un catalogue Quest SANS l'entrée Katana (2 entrées sérialisées
  au lieu de 3) → `ChainOperation failed`, repli sur le mesh PCVR. Corrigé
  (`AddressablesSetup` vérifie chaque entrée), contenu Quest + APK reconstruits,
  catalogue vérifié au casque : `Katana_Quest` appliqué à 2 sabres (132 sommets),
  `fallback=False handles=3`, variante GameFX Quest.
- 1 run de référence (casque porté), 75 coupes sur 3 parties. Scénario non identique
  au run avant ni au PC (physique à 72 fps), comparaison normalisée par coupe et par
  minute (durées hors pic).

## 3. Jeu libre Quest — fait (logs partiels)

- 31 coupes réelles au katana (1,1 à 2,6 m/s), 2 parties, touches de bombe 1/3 et 2/3,
  retour au menu ; les logs s'arrêtent là (casque reposé).
- Visuel confirmé par le joueur (déclaratif) : jus à la couleur du fruit, explosion
  complète à la 3e touche, katana Quest, plusieurs parties sans fruit fantôme.

## 4. Test PCVR via Link — fait (déclaratif)

- Variante PCVR des effets et katana détaillé confirmés par le joueur via Link.
- À noter : les runs PC de bench « après » (build et Play Mode, sans casque) ont, eux,
  chargé la variante Quest (dernier contenu Addressables généré = Quest), sans impact
  rendu en `-batchmode -nographics` — détail dans `mesures-apres/protocole.md`.

## 5. Captures Profiler — pas pu, documenté

- Connexion Profiler → Quest impossible pendant les runs (éditeur fermé) ;
  `adb exec-out screencap` produit un fichier vide sur Quest 3 (restriction Meta).
- Les figures du rapport sont des graphiques tracés depuis les mesures
  ProfilerRecorder (`captures-profiler/`), pas des captures d'écran du Profiler.

## 6. Clôture — fait

- Tableaux Quest du rapport remplis depuis les CSV récupérés, chiffres recalculés
  depuis `frames.csv` (pic système exclu des deux côtés, taux par minute sur durée
  hors pic). Les `frames.csv` (34–100 Mo) ne sont pas versionnés (voir README.md).