// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core;

public sealed record StreamingBudgets(long CpuBytes = 1073741824L, long GpuBytes = 536870912L, long WorkerReservationBytes = 402653184L, long MaximumMeshBytes = 33554432L, long MaximumSourceBytes = 33554432L, long MaximumSectorBytes = 67108864L, int MaximumSectors = 24, int MaximumPendingMeshes = 128, int MaximumWorkers = 1)
{
	public void Validate()
	{
		bool flag = CpuBytes <= WorkerReservationBytes || WorkerReservationBytes <= 0 || GpuBytes <= 0 || MaximumMeshBytes <= 0 || MaximumMeshBytes > GpuBytes || MaximumMeshBytes > CpuBytes - WorkerReservationBytes || MaximumSourceBytes <= 0 || MaximumSectorBytes <= 0;
		if (!flag)
		{
			int maximumSectors = MaximumSectors;
			bool flag2 = ((maximumSectors < 1 || maximumSectors > 4096) ? true : false);
			flag = flag2;
		}
		bool flag3 = flag;
		if (!flag3)
		{
			int maximumSectors = MaximumPendingMeshes;
			bool flag2 = ((maximumSectors < 1 || maximumSectors > 4096) ? true : false);
			flag3 = flag2;
		}
		bool flag4 = flag3;
		if (!flag4)
		{
			int maximumSectors = MaximumWorkers;
			bool flag2 = ((maximumSectors < 1 || maximumSectors > 32) ? true : false);
			flag4 = flag2;
		}
		if (flag4)
		{
			throw new ArgumentOutOfRangeException("CpuBytes", "Invalid streaming budgets.");
		}
	}
}
