// The network guard listens process-wide, so unit tests must not run in parallel with a test that opens a socket on
// purpose; the whole unit assembly runs serially (it takes well under a second).
[assembly: CollectionBehavior(DisableTestParallelization = true)]
