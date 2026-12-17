// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NCWE.Core;

public static class NodeReferences
{
	public static string Validate(string reference)
	{
		if (reference.Length == 0)
		{
			return reference;
		}
		if (reference.Length > 250 || !reference.StartsWith("$/", StringComparison.Ordinal) || reference.Length == 2 || reference.EndsWith('/') || reference.Contains("//") || reference.Split('/').Any((string p) => (p == "." || p == "..") ? true : false) || reference.Substring(2).Any((char c) =>
		{
			bool flag = char.IsAsciiLetterOrDigit(c);
			if (!flag)
			{
				bool flag2;
				switch (c)
				{
				case '#':
				case '-':
				case '.':
				case '/':
				case '_':
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			return !flag;
		}))
		{
			throw new InvalidDataException("A NodeRef starts with $/ and uses letters, digits, /, #, _, - or . (250 characters maximum).");
		}
		return reference;
	}

	public static string Generated(Guid project, string id, string name)
	{
		string text = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
		if (id.StartsWith("e:", StringComparison.Ordinal) || id.StartsWith("a:", StringComparison.Ordinal))
		{
			id = id.Substring(2);
		}
		return $"$/mod/ncwe_{project:N}/#{((text.Length == 0) ? "entity" : text.Substring(0, Math.Min(text.Length, 40)))}_{id.Substring(0, Math.Min(id.Length, 12))}";
	}

	public static string Of(ProjectData project, string id)
	{
		if (project.Changes.Added.TryGetValue(id, out AuthoredPlacement value))
		{
			return value.NodeReference;
		}
		if (!project.Changes.Elements.TryGetValue(id, out AuthoredElement value2))
		{
			return "";
		}
		if (value2.ReplacesNativePopulation)
		{
			return $"NodeRef.x{value2.NativePopulationId:X}";
		}
		if (value2.NodeReference.Length > 0)
		{
			return value2.NodeReference;
		}
		string result;
		if (PopulationRules.IsPopulation(value2.Properties.Kind))
		{
			result = Generated(project.Id, id, "population");
		}
		else
		{
			ElementKind kind = value2.Properties.Kind;
			bool flag = (uint)(kind - 5) <= 1u;
			result = (flag ? Generated(project.Id, id, value2.Name) : "");
		}
		return result;
	}

	public static void ValidateProject(ProjectData project)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (string item in project.Changes.Added.Keys.Concat(project.Changes.Elements.Keys))
		{
			AuthoredElement? valueOrDefault = CollectionExtensions.GetValueOrDefault(project.Changes.Elements, item);
			string text = (((object)valueOrDefault != null && valueOrDefault.ReplacesNativePopulation) ? PopulationRules.Reference(Of(project, item), required: true) : Validate(Of(project, item)));
			if (text.Length != 0 && !dictionary.TryAdd(text, item))
			{
				throw new InvalidDataException("Duplicate NodeRef: " + text);
			}
		}
	}
}
