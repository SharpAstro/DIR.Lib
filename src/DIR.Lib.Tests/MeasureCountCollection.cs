namespace DIR.Lib.Tests;

/// <summary>
/// Runs the classes that bound measure-memo lookups or counted text measures one at a time. The kept table
/// behind <c>Layout.MeasureMemo&lt;float&gt;</c> (NodeFacts) is process-wide and turns by entry count (32,768),
/// so while other classes arrange in parallel their inserts can turn it between two frames of a test here, and
/// a miss then re-measures rows the test expects to be kept (#354: 752 lookups against a bound of 400 in a
/// whole-suite run). Disabling parallelization for this collection removes those inserts; no bound is loosened.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MeasureCountCollection
{
    public const string Name = "MeasureCount";
}
