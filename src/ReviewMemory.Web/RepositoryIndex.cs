using ReviewMemory.Storage;

namespace ReviewMemory.Web;

public sealed record RepositoryIndex(string Repository, SearchRepository Search, bool ShowVerifiedDecisions);
