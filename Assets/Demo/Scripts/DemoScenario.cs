using System.Collections;

// Une démo = une fonctionnalité, rejouée à l'identique : durée fixe, caméra fixe, entrées simulées.
// Run se termine avant Duration ; le directeur complète jusqu'à Duration, puis remet la scène en place.
public abstract class DemoScenario
{
    public abstract string Id { get; }        // argument -demo et nom des captures
    public abstract string Title { get; }     // titre affiché
    public abstract string Origin { get; }    // Part du CTP d'origine
    public abstract float Duration { get; }   // s (temps de jeu)

    public abstract IEnumerator Run(DemoDirector demo);

    public virtual void Cleanup(DemoDirector demo) { }
}
