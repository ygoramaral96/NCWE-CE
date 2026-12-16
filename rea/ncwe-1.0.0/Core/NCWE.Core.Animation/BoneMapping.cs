using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;

namespace NCWE.Core.Animation;

public static class BoneMapping
{
	public enum Part
	{
		None,
		Hips,
		Spine,
		Neck,
		Head,
		Shoulder,
		UpperArm,
		ForeArm,
		Hand,
		Thigh,
		Calf,
		Foot,
		Toe,
		Thumb,
		Index,
		Middle,
		Ring,
		Pinky
	}

	public readonly record struct Reading(char Side, Part Part, int Number);

	private static readonly string[] Spines = new string[4] { "Spine", "Spine1", "Spine2", "Spine3" };

	public static readonly string[] Required = new string[12]
	{
		"Hips", "Head", "LeftArm", "RightArm", "LeftForeArm", "RightForeArm", "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg",
		"LeftFoot", "RightFoot"
	};

	public static readonly IReadOnlyDictionary<string, string> PrimaryChild = BuildChildren();

	private static Dictionary<string, string> BuildChildren()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["Hips"] = "Spine",
			["Spine"] = "Spine1",
			["Spine1"] = "Spine2",
			["Spine2"] = "Spine3",
			["Spine3"] = "Neck",
			["Neck"] = "Head"
		};
		string[] array = new string[2] { "Left", "Right" };
		foreach (string text in array)
		{
			(string, string)[] array2 = new (string, string)[7]
			{
				("Shoulder", "Arm"),
				("Arm", "ForeArm"),
				("ForeArm", "Hand"),
				("Hand", "HandMiddle1"),
				("UpLeg", "Leg"),
				("Leg", "Foot"),
				("Foot", "ToeBase")
			};
			for (int j = 0; j < array2.Length; j++)
			{
				var (text2, text3) = array2[j];
				dictionary[text + text2] = text + text3;
			}
			dictionary[text + "InHandThumb"] = text + "HandThumb1";
			dictionary[text + "HandThumb1"] = text + "HandThumb2";
			string[] array3 = new string[4] { "Index", "Middle", "Ring", "Pinky" };
			foreach (string text4 in array3)
			{
				dictionary[text + "InHand" + text4] = text + "Hand" + text4 + "1";
				dictionary[text + "Hand" + text4 + "1"] = text + "Hand" + text4 + "2";
				dictionary[text + "Hand" + text4 + "2"] = text + "Hand" + text4 + "3";
			}
		}
		return dictionary;
	}

	[GeneratedRegex("[^a-z0-9]+")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex Separators()
	{
		return _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Separators_0.Instance;
	}

	[GeneratedRegex("(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z])(?=[0-9])|(?<=[0-9])(?=[A-Za-z])")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex WordBreaks()
	{
		return _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__WordBreaks_1.Instance;
	}

	public static string[] Words(string name)
	{
		int num = Math.Max(name.LastIndexOf(':'), name.LastIndexOf('|'));
		if (num >= 0 && num < name.Length - 1)
		{
			name = name.Substring(num + 1);
		}
		string text = WordBreaks().Replace(name, " ");
		List<string> list = (from w in Separators().Split(text.ToLowerInvariant())
			where w.Length > 0
			select w).ToList();
		string[] array = new string[21]
		{
			"mixamorig", "mixamorig1", "mixamorig2", "def", "org", "mch", "cc", "base", "bip", "bip01",
			"bip001", "b", "jnt", "joint", "bone", "skel", "sk", "armature", "rig", "c",
			"ctrl"
		};
		while (true)
		{
			bool flag = list.Count > 1;
			if (flag)
			{
				bool flag2 = array.Contains(list[0]);
				if (!flag2)
				{
					string text2 = list[0];
					bool flag3 = ((text2 == "01" || text2 == "001") ? true : false);
					flag2 = flag3 && list.Count > 1;
				}
				flag = flag2;
			}
			if (!flag)
			{
				break;
			}
			list.RemoveAt(0);
		}
		return list.ToArray();
	}

	public static Reading Read(string name)
	{
		List<string> list = Words(name).ToList();
		if (list.Count == 0)
		{
			return default;
		}
		string text = string.Concat(list);
		string[] ignored = new string[34]
		{
			"end", "nub", "tip", "twist", "roll", "pole", "target", "helper", "jiggle", "breast",
			"eye", "jaw", "tongue", "teeth", "lid", "brow", "lip", "cheek", "ear", "nose",
			"prop", "weapon", "trajectory", "reference", "attach", "socket", "camera", "light", "ik", "corrective",
			"share", "bend", "dummy", "null"
		};
		if (list.Any((string x) => ignored.Contains(x)) || (text.EndsWith("end", StringComparison.Ordinal) && text.Length > 3 && !text.EndsWith("hand", StringComparison.Ordinal)))
		{
			return default;
		}
		char c = '\0';
		int num = list.FindIndex((string x) =>
		{
			switch (x)
			{
			case "l":
			case "left":
			case "lf":
			case "lft":
				return true;
			default:
				return false;
			}
		});
		bool flag;
		bool flag2;
		if (num >= 0)
		{
			c = 'L';
			list.RemoveAt(num);
		}
		else if ((num = list.FindIndex((string x) =>
		{
			switch (x)
			{
			case "r":
			case "right":
			case "rt":
			case "rgt":
				return true;
			default:
				return false;
			}
		})) >= 0)
		{
			c = 'R';
			list.RemoveAt(num);
		}
		else if (text.StartsWith("left", StringComparison.Ordinal))
		{
			c = 'L';
			list[0] = list[0].Substring(4);
		}
		else if (text.StartsWith("right", StringComparison.Ordinal))
		{
			c = 'R';
			list[0] = list[0].Substring(5);
		}
		else
		{
			flag = list[0].Length > 1;
			if (flag)
			{
				char c2 = list[0][0];
				flag2 = ((c2 == 'l' || c2 == 'r') ? true : false);
				flag = flag2;
			}
			if (flag && IsPartWord(list[0].Substring(1)))
			{
				c = ((list[0][0] == 'l') ? 'L' : 'R');
				list[0] = list[0].Substring(1);
			}
		}
		list.RemoveAll((string x) => x.Length == 0);
		int number = -1;
		string text2 = list.LastOrDefault((string x) => x.All(char.IsAsciiDigit));
		if (text2 != null)
		{
			string s;
			if (text2.Length <= 3)
			{
				s = text2;
			}
			else
			{
				s = text2.Substring(text2.Length - 3);
			}
			number = int.Parse(s, CultureInfo.InvariantCulture);
			list.Remove(text2);
		}
		bool flag3 = list.Remove("metacarpal") | list.Remove("palm") | list.Remove("meta");
		string text3 = string.Concat(list);
		if (text3.StartsWith("inhand", StringComparison.Ordinal))
		{
			flag3 = true;
		}
		Part part;
		switch (text3)
		{
		case "hips":
		case "hip":
		case "pelvis":
			if (c == '\0')
			{
				part = Part.Hips;
				break;
			}
			goto default;
		case "back":
		case "spine":
		case "chest":
		case "torso":
		case "waist":
		case "spineupper":
		case "upperchest":
		case "spinelower":
		case "abdomen":
		case "spinemid":
		case "lowerback":
			part = ((c == '\0') ? Part.Spine : Part.None);
			break;
		case "neck":
			part = ((c == '\0') ? Part.Neck : Part.None);
			break;
		case "head":
			part = ((c == '\0') ? Part.Head : Part.None);
			break;
		case "collar":
		case "collarbone":
		case "shoulder":
		case "clavicle":
			part = Part.Shoulder;
			break;
		case "arm":
		case "uparm":
		case "humerus":
		case "upperarm":
			part = Part.UpperArm;
			break;
		case "radius":
		case "loarm":
		case "elbow":
		case "forearm":
		case "lowerarm":
			part = Part.ForeArm;
			break;
		case "hand":
		case "wrist":
			part = Part.Hand;
			break;
		case "upleg":
		case "thigh":
		case "femur":
		case "upperleg":
			part = Part.Thigh;
			break;
		case "calf":
		case "shin":
		case "knee":
		case "leg":
		case "loleg":
		case "tibia":
		case "lowerleg":
			part = Part.Calf;
			break;
		case "foot":
		case "ankle":
			part = Part.Foot;
			break;
		case "ball":
		case "toes":
		case "toe":
		case "toebase":
		case "football":
			part = Part.Toe;
			break;
		default:
			part = Finger(text3);
			break;
		}
		Part part2 = part;
		if (part2 >= Part.Shoulder && c == '\0')
		{
			return default;
		}
		flag = ((text3 == "finger" || text3 == "fingers") ? true : false);
		flag2 = flag;
		bool flag4;
		if (flag2)
		{
			if (text2 != null)
			{
				int length = text2.Length;
				if ((uint)(length - 1) <= 1u)
				{
					flag4 = true;
					goto IL_0a94;
				}
			}
			flag4 = false;
			goto IL_0a94;
		}
		goto IL_0a98;
		IL_0a98:
		if (flag2)
		{
			int num2 = text2[0] - 48;
			int num3 = ((text2.Length == 2) ? (text2[1] - 48) : 0);
			part2 = num2 switch
			{
				0 => Part.Thumb, 
				1 => Part.Index, 
				2 => Part.Middle, 
				3 => Part.Ring, 
				4 => Part.Pinky, 
				_ => Part.None, 
			};
			number = num3 + 1;
			if (c == '\0')
			{
				return default;
			}
		}
		if (flag3 && part2 >= Part.Thumb)
		{
			number = 0;
		}
		return new Reading(c, part2, number);
		IL_0a94:
		flag2 = flag4;
		goto IL_0a98;
	}

	private static Part Finger(string key)
	{
		switch (key)
		{
		case "thumb":
		case "handthumb":
		case "thumbfinger":
		case "inhandthumb":
		case "fthumb":
			return Part.Thumb;
		case "index":
		case "handindex":
		case "indexfinger":
		case "inhandindex":
		case "findex":
		case "pointer":
			return Part.Index;
		case "middle":
		case "fmiddle":
		case "handmiddle":
		case "inhandmiddle":
		case "middlefinger":
			return Part.Middle;
		case "fring":
		case "inhandring":
		case "ringfinger":
		case "ring":
		case "handring":
			return Part.Ring;
		case "pinky":
		case "small":
		case "handpinky":
		case "pinkyfinger":
		case "inhandpinky":
		case "fpinky":
		case "little":
		case "littlefinger":
			return Part.Pinky;
		default:
			return Part.None;
		}
	}

	private static bool IsPartWord(string w)
	{
		switch (w)
		{
		case "hand":
		case "ring":
		case "toes":
		case "calf":
		case "foot":
		case "index":
		case "pinky":
		case "femur":
		case "wrist":
		case "upleg":
		case "thigh":
		case "tibia":
		case "thumb":
		case "clavicle":
		case "shoulder":
		case "upperarm":
		case "forearm":
		case "humerus":
		case "leg":
		case "toe":
		case "arm":
		case "hip":
		case "middle":
		case "radius":
			return true;
		default:
			return false;
		}
	}

	public static Dictionary<string, string> Auto(SourceSkeleton skeleton)
	{
		Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
		CyberpunkRig rig = CyberpunkRig.Load(AnimBody.Male);
		if (rig.Joints.Count((int j) => skeleton.ByName.ContainsKey(rig.Bones[j].Name)) >= 60)
		{
			int[] joints = rig.Joints;
			foreach (int num2 in joints)
			{
				if (skeleton.ByName.ContainsKey(rig.Bones[num2].Name))
				{
					result[rig.Bones[num2].Name] = rig.Bones[num2].Name;
				}
			}
			return result;
		}
		Reading[] readings = skeleton.Bones.Select((SourceBone b) => Read(b.Name)).ToArray();
		int num3 = Pick(Part.Hips, '\0');
		if (num3 < 0)
		{
			int lt = Pick(Part.Thigh, 'L');
			int rt = Pick(Part.Thigh, 'R');
			if (lt >= 0 && rt >= 0)
			{
				num3 = (from i in Enumerable.Range(0, skeleton.Bones.Length)
					where skeleton.IsAncestor(i, lt) && skeleton.IsAncestor(i, rt)
					select i).OrderByDescending(skeleton.Depth).FirstOrDefault(-1);
			}
		}
		Set("Hips", num3);
		int head = Pick(Part.Head, '\0');
		int num4 = Pick(Part.Neck, '\0', (int i) => head < 0 || skeleton.IsAncestor(i, head));
		if (head < 0)
		{
			List<int> list = (from i in Enumerable.Range(0, readings.Length)
				where readings[i].Part == Part.Spine
				select i).OrderBy(skeleton.Depth).ToList();
			if (list.Count >= 5)
			{
				if (skeleton.IsAncestor(list[list.Count - 2], list[list.Count - 1]))
				{
					head = list[list.Count - 1];
					if (num4 < 0)
					{
						num4 = list[list.Count - 2];
					}
				}
			}
		}
		Set("Head", head);
		Set("Neck", num4);
		int num5 = ((num4 >= 0) ? num4 : head);
		if (num5 >= 0)
		{
			List<int> list2 = new List<int>();
			int parent = skeleton.Bones[num5].Parent;
			while (parent >= 0 && parent != num3)
			{
				list2.Add(parent);
				parent = skeleton.Bones[parent].Parent;
			}
			list2.Reverse();
			List<int> list3 = list2.Where((int i) => readings[i].Part == Part.Spine).ToList();
			if (list3.Count == 0)
			{
				list3 = list2;
			}
			if (list3.Count > 0)
			{
				if (list3.Count >= Spines.Length)
				{
					for (int num6 = 0; num6 < Spines.Length; num6++)
					{
						Set(Spines[num6], list3[(int)MathF.Round((float)(num6 * (list3.Count - 1)) / (float)(Spines.Length - 1))]);
					}
				}
				else
				{
					for (int num7 = 0; num7 < list3.Count; num7++)
					{
						Set(Spines[num7], list3[num7]);
					}
				}
			}
		}
		(char, string)[] array = new (char, string)[2]
		{
			('L', "Left"),
			('R', "Right")
		};
		for (int num = 0; num < array.Length; num++)
		{
			(char, string) tuple = array[num];
			char side = tuple.Item1;
			string item = tuple.Item2;
			int hand = Pick(Part.Hand, side);
			int bone = Pick(Part.Shoulder, side, (int i) => hand < 0 || skeleton.IsAncestor(i, hand));
			int bone2 = Pick(Part.UpperArm, side, (int i) => hand < 0 || skeleton.IsAncestor(i, hand));
			int bone3 = Pick(Part.ForeArm, side, (int i) => hand < 0 || skeleton.IsAncestor(i, hand));
			int foot = Pick(Part.Foot, side);
			int bone4 = Pick(Part.Thigh, side, (int i) => foot < 0 || skeleton.IsAncestor(i, foot));
			int bone5 = Pick(Part.Calf, side, (int i) => foot < 0 || skeleton.IsAncestor(i, foot));
			int bone6 = Pick(Part.Toe, side, (int i) => foot < 0 || skeleton.IsAncestor(foot, i));
			Set(item + "Shoulder", bone);
			Set(item + "Arm", bone2);
			Set(item + "ForeArm", bone3);
			Set(item + "Hand", hand);
			Set(item + "UpLeg", bone4);
			Set(item + "Leg", bone5);
			Set(item + "Foot", foot);
			Set(item + "ToeBase", bone6);
			if (hand < 0)
			{
				continue;
			}
			(Part, string)[] array2 = new (Part, string)[5]
			{
				(Part.Thumb, "Thumb"),
				(Part.Index, "Index"),
				(Part.Middle, "Middle"),
				(Part.Ring, "Ring"),
				(Part.Pinky, "Pinky")
			};
			for (int num8 = 0; num8 < array2.Length; num8++)
			{
				(Part, string) tuple2 = array2[num8];
				Part part = tuple2.Item1;
				string item2 = tuple2.Item2;
				List<int> chain = (from i in Enumerable.Range(0, readings.Length)
					where readings[i].Part == part && readings[i].Side == side && skeleton.IsAncestor(hand, i)
					select i).OrderBy(skeleton.Depth).ThenBy((int i) => readings[i].Number).ToList();
				if (chain.Count == 0)
				{
					continue;
				}
				if (chain.Count >= 4 && readings[chain[0]].Number != 0 && !skeleton.Bones.Any((SourceBone b) =>
				{
					int parent2 = b.Parent;
					List<int> list4 = chain;
					return parent2 == list4[list4.Count - 1];
				}))
				{
					chain.RemoveAt(chain.Count - 1);
				}
				if (part == Part.Thumb)
				{
					string[] array3 = new string[3]
					{
						item + "InHandThumb",
						item + "HandThumb1",
						item + "HandThumb2"
					};
					for (int num9 = 0; num9 < Math.Min(3, chain.Count); num9++)
					{
						Set(array3[num9], chain[num9]);
					}
				}
				else
				{
					int num10 = ((chain.Count >= 4) ? 1 : 0);
					if (chain.Count >= 4)
					{
						Set(item + "InHand" + item2, chain[0]);
					}
					for (int num11 = 0; num11 < 3 && num10 + num11 < chain.Count; num11++)
					{
						Set(item + "Hand" + item2 + (num11 + 1), chain[num10 + num11]);
					}
				}
			}
		}
		return result;
		int Pick(Part part2, char c, Func<int, bool>? where = null)
		{
			int[] array4 = (from i in Enumerable.Range(0, readings.Length)
				where readings[i].Part == part2 && readings[i].Side == c && (@where?.Invoke(i) ?? true)
				orderby skeleton.Depth(i), (readings[i].Number >= 0) ? readings[i].Number : (-1)
				select i).ToArray();
			if (array4.Length == 0)
			{
				return -1;
			}
			return array4[0];
		}
		void Set(string joint, int num12)
		{
			if (num12 >= 0)
			{
				result[joint] = skeleton.Bones[num12].Name;
			}
		}
	}

	public static string[] Missing(IReadOnlyDictionary<string, string> mapping, SourceSkeleton skeleton)
	{
		return Required.Where((string j) => !mapping.TryGetValue(j, out string value) || !skeleton.ByName.ContainsKey(value)).ToArray();
	}

	public static string Convention(SourceSkeleton skeleton)
	{
		string[] array = skeleton.Bones.Select((SourceBone b) => b.Name).ToArray();
		if (CyberpunkRig.Load(AnimBody.Male).Joints.Count((int j) => skeleton.ByName.ContainsKey(CyberpunkRig.Load(AnimBody.Male).Bones[j].Name)) >= 60)
		{
			return "Cyberpunk 2077";
		}
		if (array.Any((string n) => n.StartsWith("mixamorig", StringComparison.OrdinalIgnoreCase)))
		{
			return "Mixamo";
		}
		if (array.Any((string n) => n.StartsWith("DEF-", StringComparison.Ordinal)))
		{
			return "Blender Rigify";
		}
		if (array.Any((string n) => n.StartsWith("Bip0", StringComparison.OrdinalIgnoreCase)))
		{
			return "3ds Max Biped";
		}
		if (array.Any((string n) => n.StartsWith("CC_Base", StringComparison.OrdinalIgnoreCase)))
		{
			return "Character Creator";
		}
		if (array.Contains("pelvis") && array.Contains("spine_01"))
		{
			return "Unreal Engine";
		}
		if (array.Contains("LowerBack") || array.Contains("LHipJoint"))
		{
			return "Motion capture (CMU)";
		}
		if (array.Contains("Hips") && array.Contains("LeftUpLeg"))
		{
			return "Humanoid (Mixamo-style names)";
		}
		return "Generic";
	}
}
