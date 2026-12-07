using System.CommandLine;
using Npgsql;
using ReviewMemory.Core.Decisions;
using ReviewMemory.Storage;

namespace ReviewMemory.Cli;

internal static class VerifiedDecisionCommands
{
    public static Command Create(Option<string?> connectionString, Func<string?, string> resolveConnectionString)
    {
        var command = new Command("decision", "Manage verified decisions in the local review index");
        var save = new Command("save", "Record a decision supported by an indexed GitHub discussion");
        var list = new Command("list", "List active and superseded decisions for a repository");
        var supersede = new Command("supersede", "Keep a decision in the record and stop surfacing it during review");
        command.Add(save);
        command.Add(list);
        command.Add(supersede);

        var sourceOption = Required("--source", "GitHub URL of the indexed review discussion");
        var scopeOption = Required("--scope", "Repository-relative file or directory");
        var decisionOption = Required("--decision", "Decision confirmed by the reviewer");
        var rationaleOption = Required("--rationale", "Reason for the decision");
        var appliesOption = Required("--applies-when", "Conditions under which the decision applies");
        var byOption = Required("--by", "Name of the reviewer recording the decision");
        foreach (var option in new[] { sourceOption, scopeOption, decisionOption, rationaleOption, appliesOption, byOption })
        {
            save.Add(option);
        }

        var repository = new Argument<string>("repo") { Description = "GitHub repository in owner/name form" };
        var id = new Argument<long>("id") { Description = "Decision ID from decision list" };
        var reason = Required("--reason", "Reason the decision was superseded");
        list.Add(repository);
        supersede.Add(repository);
        supersede.Add(id);
        supersede.Add(reason);
        save.Add(connectionString);
        list.Add(connectionString);
        supersede.Add(connectionString);

        save.SetAction(async (result, cancellationToken) =>
        {
            var source = ReviewDiscussionReference.Parse(result.GetValue(sourceOption)!.Trim());
            var scope = result.GetValue(scopeOption)!.Trim().TrimEnd('/');
            var decision = result.GetValue(decisionOption)!.Trim();
            var rationale = result.GetValue(rationaleOption)!.Trim();
            var appliesWhen = result.GetValue(appliesOption)!.Trim();
            var recordedBy = result.GetValue(byOption)!.Trim();
            if (source is null || scope.Contains('\\') ||
                scope.Split('/').Any(part => part is "" or "." or "..") ||
                new[] { decision, rationale, appliesWhen, recordedBy }.Any(string.IsNullOrWhiteSpace))
            {
                return Error("Provide a GitHub discussion URL, a repository-relative scope, and non-empty decision details.", 2);
            }

            return await RunAsync(resolveConnectionString(result.GetValue(connectionString)), async decisions =>
            {
                var saved = await decisions.SaveAsync(source, scope, decision, rationale, appliesWhen, recordedBy, cancellationToken);
                if (saved is null)
                {
                    return Error("The source discussion is missing from this index. Index its pull request before saving a decision.");
                }

                Console.WriteLine($"Saved decision #{saved} for {source.Url}");
                return 0;
            }, cancellationToken);
        });

        list.SetAction(async (result, cancellationToken) =>
        {
            var repo = result.GetValue(repository)!;
            if (!IsRepository(repo))
            {
                return Error("Provide a repository in owner/name form.", 2);
            }

            return await RunAsync(resolveConnectionString(result.GetValue(connectionString)), async decisions =>
            {
                var records = await decisions.ListAsync(repo, cancellationToken);
                foreach (var record in records)
                {
                    var entry = record.Decision;
                    Console.WriteLine($"#{entry.Id} {(record.SupersededAt is null ? "Active" : "Superseded")} | {entry.Scope}");
                    Console.WriteLine(entry.Decision);
                    Console.WriteLine($"Applies when: {entry.AppliesWhen}");
                    Console.WriteLine($"Rationale: {entry.Rationale}");
                    Console.WriteLine($"Recorded by {entry.RecordedBy} on {entry.RecordedAt:yyyy-MM-dd}");
                    Console.WriteLine(record.SourceUrl);
                    if (record.SupersededAt is { } date)
                    {
                        Console.WriteLine($"Superseded on {date:yyyy-MM-dd}: {record.SupersededReason}");
                    }

                    Console.WriteLine();
                }

                if (records.Count == 0)
                {
                    Console.WriteLine($"No decisions recorded for {repo}.");
                }

                return 0;
            }, cancellationToken);
        });

        supersede.SetAction(async (result, cancellationToken) =>
        {
            var repo = result.GetValue(repository)!;
            var decisionId = result.GetValue(id);
            var explanation = result.GetValue(reason)!.Trim();
            if (!IsRepository(repo) || decisionId <= 0 || explanation.Length == 0)
            {
                return Error("Provide a repository, a positive decision ID, and a supersession reason.", 2);
            }

            return await RunAsync(resolveConnectionString(result.GetValue(connectionString)), async decisions =>
            {
                if (!await decisions.SupersedeAsync(repo, decisionId, explanation, cancellationToken))
                {
                    return Error($"No active decision #{decisionId} was found for {repo}.");
                }

                Console.WriteLine($"Superseded decision #{decisionId} for {repo}.");
                return 0;
            }, cancellationToken);
        });

        return command;
    }

    private static Option<string> Required(string name, string description) => new(name)
    {
        Required = true,
        Description = description,
    };

    private static bool IsRepository(string value) =>
        value.Split('/') is [var owner, var repo] && owner.Trim().Length > 0 && repo.Trim().Length > 0;

    private static async Task<int> RunAsync(string connectionString, Func<VerifiedDecisionRepository, Task<int>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var dataSource = NpgsqlDataSource.Create(connectionString);
            await DbMigrations.ApplyAsync(dataSource, cancellationToken);
            return await action(new VerifiedDecisionRepository(dataSource));
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation &&
                                                   exception.ConstraintName == "idx_active_verified_review_decisions_source")
        {
            return Error("An active decision already exists for this discussion. Use decision list to find its ID and supersede it first.");
        }
        catch (NpgsqlException exception)
        {
            return Error($"The decision command could not access the index. {exception.Message}");
        }
    }

    private static int Error(string message, int code = 1)
    {
        Console.Error.WriteLine(message);
        return code;
    }
}
