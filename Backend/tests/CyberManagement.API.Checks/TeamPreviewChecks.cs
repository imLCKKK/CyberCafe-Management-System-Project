using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CyberManagement.API;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.DTOs.Tournaments;
using CyberManagement.Application.Services;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using CyberManagement.Infrastructure.TeamBalancing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

// Test host only. Exercises the real ML.NET fit/predict path without enabling fixture artifacts in production.
internal sealed class PreviewFixtureScorer : ITeamBalanceScorer
{
    private readonly TeamBalanceMlModel model = TeamBalanceMlModel.Fit(Enumerable.Range(0, 100).Select(i =>
    {
        var x = new double[10]; x[0] = i - 50;
        return (i >= 50, x);
    }), .1f, false);
    public string ModelVersion => "preview-test-only";
    public string ModelSha256 => "test-only";
    public string DatasetVersion => "generated-fixture";
    public IReadOnlyList<double> TrainingMedians => new double[] { 50, 20, 120, 1 };
    public bool Supports(string scope) => scope == "Fixture scope";
    public int LastBatchSize { get; private set; }
    public double[] Predict(IReadOnlyList<double[]> differences)
    {
        LastBatchSize = differences.Count;
        return model.Predict(differences);
    }
}

internal static class TeamPreviewChecks
{
    public static async Task<(Tournament Tournament, List<TournamentRegistration> Registrations)> SeedAsync(
        ApplicationDbContext db, int? realtimeRound = null, GameRank? sharedRank = null)
    {
        var admin = await db.Employees.SingleAsync(e => e.Username == "admin");
        var game = sharedRank?.Game ?? new Game { GameName = "VALORANT", TeamSize = 5, IsActive = true };
        var t = new Tournament { Game = game, CreatedBy = admin.EmployeeId,
            TournamentName = realtimeRound is int round ? $"LAN teams {round:00}" : "Preview integration",
            Status = "RegistrationClosed", RegistrationStart = DateTime.UtcNow.AddDays(-1),
            RegistrationEnd = DateTime.UtcNow, FullRefundBeforeUtc = DateTime.UtcNow, StartTime = DateTime.UtcNow.AddHours(1) };
        var rank = sharedRank ?? new GameRank { Game = game, RankName = "Declared", RankOrder = 1 };
        var rows = new List<TournamentRegistration>();
        for (var i = 0; i < 10; i++)
        {
            var riot = $"Preview{realtimeRound:D2}{i}#VN";
            var phone = realtimeRound is int fixture ? $"09878{fixture:00}{i:000}" : $"098780{i:0000}";
            var r = new TournamentRegistration { Tournament = t, Rank = rank, PreferredRole = "Flex", RiotId = riot, FeeCharged = 0,
                Customer = new Customer { FullName = $"Preview {i}", Phone = phone } };
            var snapshotId = Guid.NewGuid();
            var time = DateTime.UtcNow.AddMinutes(-1);
            string Stamp(DateTime value) => value.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            var canonical = TeamBalanceJson.Canonical(new {
                provenance = new { origin = "provider", snapshotId = snapshotId.ToString(), capturedAtUtc = Stamp(time) },
                stats = new { riotId = riot, source = "opgg", queue = "competitive", scope = "Fixture scope", fetchedAt = Stamp(time),
                    sourceUpdatedAt = (string?)null, matches = 20, winRate = 50, headshotRate = 20, damagePerRound = 120, kda = 1,
                    rank = new { tier = 15 + i, division = 2, name = "Gold", label = "Gold 2" } } });
            r.StatsSnapshots.Add(new RegistrationStatsSnapshot { SnapshotId = snapshotId, RiotId = riot, FetchedAt = time, CanonicalJson = canonical });
            db.Add(r); rows.Add(r);
        }
        await db.SaveChangesAsync();
        return (t, rows);
    }

    public static async Task RunAsync(IServiceProvider services, HttpClient client, Dictionary<string,string> staff,
        string customerToken, bool hasModel, string provider, bool synthetic = false)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (t, rows) = await SeedAsync(db);
        var admin = await db.Employees.SingleAsync(e => e.EmployeeId == t.CreatedBy);
        var version = Convert.ToBase64String(t.Version);
        string Route() => $"/api/admin/tournaments/{t.TournamentId}/teams/preview";
        var checks = 0;
        void Check(bool result, string name)
        {
            if (!result) throw new Exception("Preview failed: " + name);
            checks++;
        }
        async Task<JsonElement> Post(object body, int status, string? code = null, string? bearer = null)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Route()) { Content = JsonContent.Create(body) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer ?? staff["Admin"]);
            using var response = await client.SendAsync(req);
            var content = await response.Content.ReadAsStringAsync();
            Check((int)response.StatusCode == status, $"{response.StatusCode}, expected {status}, {content}");
            if (content.Length == 0) return default;
            var json = JsonSerializer.Deserialize<JsonElement>(content);
            if (code != null) Check(json.GetProperty("code").GetString() == code, code);
            return json;
        }
        var balanced = new { strategy = "Balanced", expectedVersion = version };
        await Post(balanced, 403, bearer: customerToken);
        await Post(balanced, 403, bearer: staff["Waiter"]);
        await Post(new { strategy = "ml", expectedVersion = version }, 400, "ValidationError");
        await Post(new { strategy = "ML", expectedVersion = version, participants = new[] { 1 } }, 400, "ValidationError");
        await Post(new { strategy = "Balanced", expectedVersion = Convert.ToBase64String(Enumerable.Repeat((byte)255, 8).ToArray()) }, 409, "VersionConflict");
        var first = await Post(balanced, 200);
        var repeat = await Post(balanced, 200, bearer: staff["Manager"]);
        var plans = scope.ServiceProvider.GetRequiredService<TeamPreviewPlans>();
        var token = first.GetProperty("planToken").GetGuid();
        Check(plans.Find(token, admin.EmployeeId, t.TournamentId)?.Proposal.ProposalId == first.GetProperty("proposalId").GetString(), "server binding");
        Check(plans.Find(token, admin.EmployeeId + 1, t.TournamentId) == null, "binding owner");
        Check(repeat.GetProperty("planToken").GetGuid() != token && repeat.GetProperty("proposalId").GetString() == first.GetProperty("proposalId").GetString(), "stable proposal and separate tokens");
        var strategy = new { strategy = "ML", expectedVersion = version };
        var output = hasModel ? await Post(strategy, 200) : first;
        if (hasModel)
        {
            Check(output.GetProperty("modelVersion").GetString() == (synthetic ? CounterSyntheticScorer.Version : "preview-test-only"), "model metadata");
            if (synthetic)
            {
                Check(output.GetProperty("warnings").EnumerateArray().Any(w => w.GetString() == "SYNTHETIC_TRAINING_DATA"), "synthetic warning in preview");
                const string valid = @"Server=.\SQLEXPRESS01;Database=CyberManagement_CounterDemo_0123456789abcdef0123456789abcdef;Integrated Security=true;TrustServerCertificate=true";
                CounterSyntheticMlHost.ValidateEnvironment(valid, "Development");
                foreach (var (connection, environment) in new[] {
                    (valid, "Production"), (valid.Replace("CounterDemo_", "Other_"), "Development"),
                    (valid.Replace(@".\SQLEXPRESS01", "remote-server"), "Development"),
                    (valid.Replace("Integrated Security=true", "User ID=sa;Password=fixture"), "Development") })
                {
                    var rejected = false;
                    try { CounterSyntheticMlHost.ValidateEnvironment(connection, environment); }
                    catch (InvalidOperationException) { rejected = true; }
                    Check(rejected, "unsafe demo configuration rejected");
                }
            }
            else Check(((PreviewFixtureScorer)scope.ServiceProvider.GetRequiredService<ITeamBalanceScorer>()).LastBatchSize == 126, "all 126 partitions in one batch");
            Check(output.GetProperty("quality").GetProperty("predictedImbalance").GetDouble() < .1, "balanced ML output");
            var input = plans.Find(output.GetProperty("planToken").GetGuid(), admin.EmployeeId, t.TournamentId)!.Input;
            var solver = scope.ServiceProvider.GetRequiredService<ITeamBalancingService>();
            Check(solver.Propose(input with { Participants = input.Participants.Reverse().ToArray() }).ProposalId ==
                output.GetProperty("proposalId").GetString(), "ML reorder stable");
            var times = new double[100];
            for (var i = 0; i < times.Length; i++)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                solver.Propose(input);
                times[i] = timer.Elapsed.TotalMilliseconds;
            }
            var p95 = times.Order().ElementAt(94);
            Console.WriteLine($"Fixture warm inference p95 {p95:F2} ms, 100 runs, {Environment.Version}, {Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")}, {Environment.OSVersion}, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes} available bytes, {input.Participants.Count} players.");
            Console.WriteLine("Inference samples (ms): " + JsonSerializer.Serialize(times));
            Check(p95 <= 2000, "warm model benchmark");
        }
        else await Post(strategy, 503, "MODEL_UNAVAILABLE");
        var teams = output.GetProperty("teams").EnumerateArray().ToArray();
        var ids = teams.SelectMany(team => team.GetProperty("members").EnumerateArray()).Select(m => m.GetProperty("registrationId").GetInt32()).ToArray();
        Check(teams.Length == 2 && teams.All(team => team.GetProperty("members").GetArrayLength() == 5)
            && ids.Order().SequenceEqual(rows.Select(r => r.RegistrationId).Order()), "exact SQL roster");
        Check(!await db.Teams.AnyAsync(team => team.TournamentId == t.TournamentId)
            && (await db.Tournaments.AsNoTracking().SingleAsync(x => x.TournamentId == t.TournamentId)).Version.SequenceEqual(t.Version), "no persisted changes");
        scope.ServiceProvider.GetRequiredService<PreviewReadInterleaving>().BeforeSecondRead = async () =>
        {
            rows[0].PreferredRole = "Sentinel";
            await db.SaveChangesAsync();
        };
        await Post(balanced, 409, "TeamPlanInvalid");
        rows[0].Customer.Status = "Locked"; await db.SaveChangesAsync();
        await Post(balanced, 409, "TeamPlanInvalid");
        rows[0].Customer.Status = "Active"; rows[0].Status = "Cancelled"; await db.SaveChangesAsync();
        await Post(balanced, 409, "TeamSizeMismatch");
        rows[0].Status = "Registered"; rows[0].FeeCharged = 5000; await db.SaveChangesAsync();
        await Post(balanced, 409, "TeamPlanInvalid");
        rows[0].FeeCharged = 0;
        rows[0].Status = "Registered"; rows[0].RiotId = "Changed#VN"; await db.SaveChangesAsync();
        await Post(balanced, 422, "STATS_UNAVAILABLE");
        var legacy = new Team { TournamentId = t.TournamentId, TeamName = "Existing team" };
        db.Teams.Add(legacy);
        await db.SaveChangesAsync();
        var legacyView = await Post(balanced, 200);
        Check(legacyView.GetProperty("planToken").ValueKind == JsonValueKind.Null
            && legacyView.GetProperty("modelSource").ValueKind == JsonValueKind.Null
            && legacyView.GetProperty("warnings")[0].GetString() == "LEGACY_PLAN_METADATA_UNAVAILABLE", "legacy team kept without fabricated metadata");
        db.Remove(legacy);
        rows[0].RiotId = "Preview0#VN"; rows[0].PreferredRole = "Flex";
        await db.SaveChangesAsync();
        var plan = await Post(hasModel ? strategy : balanced, 200);
        var planToken = plan.GetProperty("planToken").GetGuid();
        var selected = plan.GetProperty("teams").EnumerateArray().Select((team,i) => new ConfirmTeam($"Final {i + 1}",
            team.GetProperty("members").EnumerateArray().Select(m => new ConfirmMember(m.GetProperty("registrationId").GetInt32(),
                m.GetProperty("assignedRole").GetString())).Reverse().ToArray())).Reverse().ToArray();
        var confirm = new ConfirmTeamsRequest(planToken, version, selected);
        async Task<(int Status, JsonElement Body, bool Replay)> TeamsCall(HttpMethod method, string bearer, object? payload = null, string? key = null, string query = "")
        {
            using var req = new HttpRequestMessage(method, $"/api/admin/tournaments/{t.TournamentId}/teams{query}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (key != null) req.Headers.Add("Idempotency-Key", key);
            if (payload != null) req.Content = JsonContent.Create(payload);
            using var response = await client.SendAsync(req);
            var bytes = await response.Content.ReadAsByteArrayAsync();
            return ((int)response.StatusCode, bytes.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(bytes),
                response.Headers.Contains("Idempotency-Replayed"));
        }
        var key = Guid.NewGuid().ToString();
        var denied = await TeamsCall(HttpMethod.Post, staff["Waiter"], confirm, key);
        Check(denied.Status == 403, "confirmation requires team.assign");
        var foreign = await TeamsCall(HttpMethod.Post, staff["Manager"], confirm, key);
        Check(foreign.Status == 409 && foreign.Body.GetProperty("code").GetString() == "InvalidPlanToken", "token bound to staff");
        rows[0].PreferredRole = "Controller"; await db.SaveChangesAsync();
        var changed = await TeamsCall(HttpMethod.Post, staff["Admin"], confirm, key);
        Check(changed.Status == 409 && changed.Body.GetProperty("code").GetString() == "TeamPlanInvalid", "confirm rechecks roster under lock");
        rows[0].PreferredRole = "Flex"; await db.SaveChangesAsync();
        var payload = JsonSerializer.SerializeToNode(confirm, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var member = payload["teams"]![0]!["members"]![0]!.AsObject();
        var originalRole = selected[0].Members[0].AssignedRole!;
        member["assignedRole"] = null;
        var explicitNull = await TeamsCall(HttpMethod.Post, staff["Admin"], payload, key);
        Check(explicitNull.Status == 400 && explicitNull.Body.GetProperty("code").GetString() == "ValidationError", "explicit null role is invalid");
        member["assignedRole"] = "wrong";
        var unknown = await TeamsCall(HttpMethod.Post, staff["Admin"], payload, key);
        Check(unknown.Status == 400 && unknown.Body.GetProperty("code").GetString() == "ValidationError", "role outside enum is invalid");
        member["assignedRole"] = TeamBalanceValidation.Roles.First(role => role != originalRole);
        var mismatch = await TeamsCall(HttpMethod.Post, staff["Admin"], payload, key);
        Check(mismatch.Status == 409 && mismatch.Body.GetProperty("code").GetString() == "TeamPlanMismatch", "valid role still bound to preview");
        var untouched = await db.Tournaments.AsNoTracking().SingleAsync(x => x.TournamentId == t.TournamentId);
        Check(!await db.Teams.AnyAsync(x => x.TournamentId == t.TournamentId)
            && !await db.AuditLogs.AnyAsync(x => x.RequestKey == key)
            && untouched.Version.SequenceEqual(t.Version) && untouched.Status == "RegistrationClosed"
            && untouched.PlanSnapshot == null, "failed confirm leaves teams, receipt, version and snapshot unchanged");
        var changedPayload = payload.DeepClone();
        member.Remove("assignedRole");
        var saved = provider == "SQL Server" ? await Task.WhenAll(
            TeamsCall(HttpMethod.Post, staff["Admin"], payload, key), TeamsCall(HttpMethod.Post, staff["Admin"], payload, key))
            : [await TeamsCall(HttpMethod.Post, staff["Admin"], payload, key), await TeamsCall(HttpMethod.Post, staff["Admin"], payload, key)];
        Check(saved.Count(x => x.Status == 201) == 1 && saved.Count(x => x.Status == 200 && x.Replay) == 1
            && JsonElement.DeepEquals(saved[0].Body, saved[1].Body), "one atomic confirmation and identical durable replay");
        var savedRole = saved[0].Body.GetProperty("items").EnumerateArray().SelectMany(team => team.GetProperty("members").EnumerateArray())
            .Single(m => m.GetProperty("registrationId").GetInt32() == selected[0].Members[0].RegistrationId);
        Check(savedRole.GetProperty("assignedRole").GetString() == originalRole, "omitted role is saved from preview");
        var durable = await TeamsCall(HttpMethod.Post, staff["Admin"], payload, key);
        Check(durable.Replay && JsonElement.DeepEquals(durable.Body, saved[0].Body), "replay after token consumption");
        var conflict = await TeamsCall(HttpMethod.Post, staff["Admin"], changedPayload, key);
        Check(conflict.Status == 409 && conflict.Body.GetProperty("code").GetString() == "IdempotencyConflict", "same key rejects a new payload");
        var locked = await TeamsCall(HttpMethod.Post, staff["Admin"], confirm, Guid.NewGuid().ToString());
        Check(locked.Status == 409 && locked.Body.GetProperty("code").GetString() == "TeamsAlreadyFormed", "new key cannot overwrite teams");
        var reread = await TeamsCall(HttpMethod.Get, staff["Manager"], query:"?page=2&pageSize=1");
        Check(reread.Status == 200 && reread.Body.GetProperty("totalCount").GetInt32() == 2
            && reread.Body.GetProperty("items")[0].GetProperty("name").GetString() == "Final 2", "second staff reads canonical saved teams with paging");
        var readPlan = await Post(strategy, 200);
        Check(readPlan.GetProperty("planToken").ValueKind == JsonValueKind.Null && readPlan.GetProperty("proposalId").GetString() == plan.GetProperty("proposalId").GetString()
            && readPlan.GetProperty("teams")[0].GetProperty("teamName").GetString() == "Final 1", "stale preview returns saved plan, preserving A/B order and source");
        var stored = await db.Tournaments.AsNoTracking().SingleAsync(x => x.TournamentId == t.TournamentId);
        using var snapshot = JsonDocument.Parse(stored.PlanSnapshot!);
        var source = snapshot.RootElement.GetProperty("sourceProposal");
        Check(stored.Status == "TeamsAssigned" && source.GetProperty("input").GetProperty("participants").GetArrayLength() == 10
            && source.GetProperty("proposal").GetProperty("modelVersion").GetString() == (hasModel ? synthetic ? CounterSyntheticScorer.Version : "preview-test-only" : null)
            && await db.TeamMembers.CountAsync(x => x.Team.TournamentId == t.TournamentId) == 10
            && await db.AuditLogs.CountAsync(x => x.RequestKey == key) == 1, "SQL snapshot pins the ten inputs and source with one audit receipt");
        if (synthetic)
            Check(source.GetProperty("proposal").GetProperty("warnings").EnumerateArray()
               .Any(w => w.GetString() == "SYNTHETIC_TRAINING_DATA"), "synthetic warning persisted");
        async Task<(int Status, JsonElement Body)> Transition(string target, string expectedVersion, int? tournamentId = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/admin/tournaments/{tournamentId ?? t.TournamentId}/transitions")
            {
                Content = JsonContent.Create(new { toStatus = target, expectedVersion })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", staff["Admin"]);
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var response = await client.SendAsync(request);
            return ((int)response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
        }
        var savedVersion = Convert.ToBase64String(stored.Version);
        Check((await Transition("Completed", savedVersion)).Status == 409, "cannot complete before starting");
        rows[0].Status = "Cancelled";
        await db.SaveChangesAsync();
        Check((await Transition("InProgress", savedVersion)).Status == 409, "cannot start with an ineligible team member");
        rows[0].Status = "Registered";
        await db.SaveChangesAsync();
        var started = await Transition("InProgress", savedVersion);
        Check(started.Status == 200 && started.Body.GetProperty("status").GetString() == "InProgress", "complete teams can start");
        var completed = await Transition("Completed", started.Body.GetProperty("version").GetString()!);
        Check(completed.Status == 200 && completed.Body.GetProperty("status").GetString() == "Completed", "in-progress tournament can complete");
        Check((await Transition("RegistrationOpen", completed.Body.GetProperty("version").GetString()!)).Status == 409,
            "completed tournament cannot reopen");
        var expired = new Tournament { GameId = t.GameId, CreatedBy = admin.EmployeeId, TournamentName = "Expired draft",
            Status = "Draft", RegistrationStart = DateTime.UtcNow.AddDays(-2),
            RegistrationEnd = DateTime.UtcNow.AddDays(-1), StartTime = DateTime.UtcNow.AddHours(1) };
        db.Tournaments.Add(expired);
        await db.SaveChangesAsync();
        Check((await Transition("RegistrationOpen", Convert.ToBase64String(expired.Version), expired.TournamentId)).Status == 409,
            "expired draft cannot open registration");
        Console.WriteLine($"{checks} preview checks passed ({provider}, generated roster, ML fixture enabled: {hasModel}).");
    }
}

internal sealed class PreviewReadInterleaving
{
    public Func<Task>? BeforeSecondRead { get; set; }
}

internal sealed class PreviewInterleavedReader(TeamPreviewRosterReader reader, PreviewReadInterleaving change) : ITeamPreviewRosterReader
{
    private int reads;
    public async Task<TeamPreviewRoster> ReadAsync(int id, string strategy, string version, CancellationToken token)
    {
        if (++reads == 2 && change.BeforeSecondRead is { } mutate)
        {
            change.BeforeSecondRead = null;
            await mutate();
        }
        return await reader.ReadAsync(id, strategy, version, token);
    }
}
