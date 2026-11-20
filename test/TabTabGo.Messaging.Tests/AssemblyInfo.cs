// The network guard listens process-wide, so unit tests must not run in parallel with a test that opens a socket on
// purpose; the whole unit assembly is one collection and runs serially (it takes a few seconds).
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]
