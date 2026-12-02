namespace DIR.Lib.Tests;

/// <summary>
/// Runs the classes that bound measure-memo lookups or counted text measures one at a time. The kept table
/// behind <c>Layout.MeasureMemo&lt;float&gt;</c> (NodeFacts) is process-wide and turns by entry count (32,768),
/// so while other classes arrange in parallel their inserts can turn it between two frames of a test here, and
/// a miss then re-measures rows the test expects to be kept (#354: 752 lookups against a bound of 400 in a
/// whole-suite run). Disabling parallelization for this collection removes those inserts; no bound is loosened.
/// Looked at and left out: <c>LayoutNodeFactsTests</c> bounds <c>NodeFacts.Count</c> on its own private instance, not the
/// shared table, so parallel classes cannot move it. The rule for adding a class, and why one green run is no proof,
/// is in CLAUDE.md (Test Structure).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MeasureCountCollection
{
    public const string Name = "MeasureCount";
}
