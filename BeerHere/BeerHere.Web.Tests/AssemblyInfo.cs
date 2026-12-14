// The quiz tests share static state (the active quiz), so they run one after the other.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
