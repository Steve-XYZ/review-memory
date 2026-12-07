using Npgsql;
using ReviewMemory.GitHub;
using ReviewMemory.Storage;
using ReviewMemory.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();
builder.Services.AddSingleton(_ => new PublicPullRequestHistory());

var repository = builder.Configuration["REVIEWMEMORY_WEB_REPOSITORY"]?.Trim();
if (!string.IsNullOrEmpty(repository))
{
    var connectionString = builder.Configuration["REVIEWMEMORY_CONNECTIONSTRING"];
    if (PullRequestLink.Parse($"https://github.com/{repository}/pull/1")?.Repository != repository ||
        string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "Set REVIEWMEMORY_WEB_REPOSITORY to owner/repo and REVIEWMEMORY_CONNECTIONSTRING to an existing public index.");
    }

    var showVerifiedDecisions = builder.Configuration.GetValue<bool>("REVIEWMEMORY_WEB_SHOW_VERIFIED_DECISIONS");
    builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
    builder.Services.AddSingleton(services => new RepositoryIndex(
        repository, new SearchRepository(services.GetRequiredService<NpgsqlDataSource>()), showVerifiedDecisions));
}

var app = builder.Build();
app.UseStaticFiles();
app.MapRazorPages();
app.Run();
