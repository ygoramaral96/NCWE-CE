// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Export;

public sealed record Open77Session(Guid AccountId, string DisplayName, string Token, DateTimeOffset ExpiresAtUtc)
{
	public string? Email { get; init; }

	public bool EmailVerified { get; init; }

	public string? Role { get; init; }
}
