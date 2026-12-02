# Mesures Part 2 (relevés J. KIM)

Mesures exécutées sur le PC et le Meta Quest 3 de Junghoon KIM (session casque du 25/11/2026),
avec les APK de référence construits depuis ce code (identifiant d'application du binôme
`com.JunghoonKIM.FruitNinjaVR` à l'époque des runs ; le dépôt le renomme ensuite en
`com.AnilBraun.FruitNinjaVR`, les commandes adb ci-dessous utilisent le nouvel identifiant).

Les `frames.csv` (une ligne par frame, 243 916 à 577 639 lignes) ne sont pas versionnés ici ;
les agrégats `summary.csv`, les `bench-summary.json`, les logs VrApi et les graphiques
`captures-profiler/` suffisent à reproduire les tableaux du rapport. Les graphiques sont
tracés depuis ProfilerRecorder, pas des captures d'écran du Profiler (éditeur fermé pendant
les runs Quest, `adb screencap` bloqué sur Quest 3).
