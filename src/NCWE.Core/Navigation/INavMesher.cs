// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Navigation;

public interface INavMesher
{
	const int Ring = 2;

	NavPatchMesh Mesh(NavFloorGrid floors, NavAgentSettings agent);

	NavFloorGrid Generate(NavFloorGrid like, NavGeometry geometry, NavAgentSettings agent, float bottom, float top);
}
