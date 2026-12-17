// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Formats.Puppets;

public static class PuppetProfiles
{
	public static PuppetModelSource Cyberpunk(PuppetBody body)
	{
		bool flag = body == PuppetBody.Female;
		string text = (flag ? "wa" : "ma");
		string value = (flag ? "woman_base" : "man_base");
		string text2 = $"base\\characters\\head\\{text}\\h0_000_{text}_c__basehead";
		string text3 = (flag ? "h0_000_wa__basehead" : "h0_000_ma_c__basehead");
		string text4 = (flag ? "he_000_wa__basehead" : "he_000_ma_c__basehead");
		Vector4 color = new Vector4(0.55f, 0.69f, 0.73f, 1f);
		Vector4 color2 = new Vector4(0.17f, 0.3f, 0.38f, 1f);
		return new PuppetModelSource(flag ? "Cyberpunk female" : "Cyberpunk male", new string[3]
		{
			$"base\\characters\\base_entities\\{value}\\{value}.rig",
			$"base\\characters\\base_entities\\{value}\\deformations_rigs\\{value}_deformations.rig",
			text2 + "\\h0_000_" + text + "_c__basehead_skeleton.rig"
		}, new PuppetMeshSource[5]
		{
			new PuppetMeshSource($"base\\characters\\common\\base_bodies\\{(flag ? "woman_average" : "man_average")}\\t0_000_{text}_base__full.mesh", color),
			new PuppetMeshSource(text2 + "\\" + text3 + ".mesh", color),
			new PuppetMeshSource(text2 + "\\" + text4 + ".mesh", new Vector4(0.24f, 0.3f, 0.32f, 1f)),
			new PuppetMeshSource("base\\characters\\garment\\citizen_casual\\torso\\t1_024_tshirt__sweater\\t1_024_" + text + "_tshirt__sweater.mesh", color2),
			new PuppetMeshSource("base\\characters\\garment\\citizen_casual\\legs\\l1_004_pants__sweatpants\\l1_004_" + text + "_pants__sweatpants.mesh", color2)
		});
	}
}
