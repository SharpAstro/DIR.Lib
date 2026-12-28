using System.Collections.Generic;
using System.Threading.Tasks;
using DIR.Lib;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>What the <see cref="SdfFontAtlas"/> tests play a host with.</summary>
internal static class SdfFontAtlasTestHost
{
    /// <summary>An atlas past its first frame, in which it reports dirty for the page it started with.</summary>
    public static SdfFontAtlas Started(SdfFontAtlas atlas)
    {
        Frame(atlas);
        atlas.IsDirty.ShouldBeFalse();
        return atlas;
    }

    /// <summary>One frame of a host: the drain, then the backend's upload of what is new.</summary>
    public static void Frame(SdfFontAtlas atlas)
    {
        atlas.BeginFrame();
        var any = false;
        for (var page = 0; page < atlas.PageCount; page++)
        {
            if (!atlas.TryGetDirtyRegion(page, out _)) continue;
            atlas.MarkPageFlushed(page);
            any = true;
        }
        atlas.CompleteFlush(any);
    }

    /// <summary>Tasks wait here until the test runs them, on its own thread and in the order they came.</summary>
    public sealed class ByHand : TaskScheduler
    {
        private readonly Queue<Task> _waiting = new();

        public int Waiting => _waiting.Count;

        public void RunNext() => TryExecuteTask(_waiting.Dequeue()).ShouldBeTrue();

        protected override void QueueTask(Task task) => _waiting.Enqueue(task);
        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;
        protected override IEnumerable<Task> GetScheduledTasks() => _waiting;
    }
}
