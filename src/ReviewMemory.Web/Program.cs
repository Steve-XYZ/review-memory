using Npgsql;
using ReviewMemory.GitHub;
using ReviewMemory.Storage;
using ReviewMemory.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();
builder.Services.AddSingleton<PublicPullRequestHistory>();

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

    builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
    builder.Services.AddSingleton(services => new RepositoryIndex(
        repository, new SearchRepository(services.GetRequiredService<NpgsqlDataSource>())));
}

var app = builder.Build();
app.UseStaticFiles();
app.MapRazorPages();
app.Run();
