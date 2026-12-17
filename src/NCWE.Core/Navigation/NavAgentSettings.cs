// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Navigation;

public readonly record struct NavAgentSettings(NavAgent Agent, float Height, float Radius, float Climb)
{
	public static readonly NavAgentSettings Human = new NavAgentSettings(NavAgent.Human, 1.8f, 0.3f, 0.6f);

	public static readonly NavAgentSettings Vehicle = new NavAgentSettings(NavAgent.Vehicle, 2.2f, 1.5f, 0.5f);

	public static NavAgentSettings Of(NavAgent agent)
	{
		if (agent != NavAgent.Vehicle)
		{
			return Human;
		}
		return Vehicle;
	}
}
