using System.Text.Json.Serialization;

namespace CyberManagement.Application.DTOs.Customers;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateCustomerProfileCommand(string FullName, string? Email);
