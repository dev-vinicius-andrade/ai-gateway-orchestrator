using System.ComponentModel.DataAnnotations;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>Body of <c>PATCH /api/gateway-configurations/{id}/enabled</c>; a missing <c>enabled</c> is a 400.</summary>
public sealed class SetGatewayEnabledRequest
{
    [Required]
    public bool? Enabled { get; set; }
}
