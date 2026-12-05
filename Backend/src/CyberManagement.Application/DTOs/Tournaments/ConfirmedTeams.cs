using System.Text.Json;
using System.Text.Json.Serialization;

namespace CyberManagement.Application.DTOs.Tournaments;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmTeamsRequest(Guid PlanToken, string ExpectedVersion, ConfirmTeam[] Teams);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmTeam(string TeamName, ConfirmMember[] Members);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmMember(int RegistrationId,
    [property: JsonConverter(typeof(ConfirmRoleConverter))] string? AssignedRole = null);

internal sealed class ConfirmRoleConverter : JsonConverter<string>
{
    public override bool HandleNull => true;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? reader.GetString()!
            : throw new JsonException("assignedRole phải là chuỗi khi được gửi.");

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

public sealed record TeamPlanBinding(int EmployeeId, TeamBalanceInput Input, TeamBalanceProposal Proposal, DateTimeOffset ExpiresAtUtc);
public sealed record SavedMember(int RegistrationId, int CustomerId, string DisplayName, int? SkillScore, string? RankName, string? AssignedRole);
public sealed record SavedTeam(int Id, int TournamentId, string Name, decimal? AvgSkillScore, SavedMember[] Members,
    string? ModelSource, string? ModelVersion, string? BaselineVersion, string Version);
public sealed record TeamPageDto(SavedTeam[] Items, int Page, int PageSize, int TotalCount);
public sealed record SavedTeamPlan(string Version, SavedTeam[] Teams, TeamBalanceProposal? Proposal);
public sealed record ConfirmTeamsResult(TeamPageDto Page, bool Replayed);

// Kept once per tournament. SourceProposal is the immutable input/output used at confirmation.
public sealed record TeamPlanSnapshot(TeamPlanBinding SourceProposal, SavedTeam[] Teams, string PointScale);
