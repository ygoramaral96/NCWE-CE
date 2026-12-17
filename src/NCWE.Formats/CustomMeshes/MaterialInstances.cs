// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.CustomMeshes;

public static class MaterialInstances
{
	public sealed record OwnTexture(string Channel, string File, Func<RgbaImage, RgbaImage> Prepare, Func<RgbaImage, TextureKind> Kind);

	public static CMaterialInstance Build(CustomMaterial m, Func<string, string, string> texture)
	{
		Dictionary<(int, char), string> channels = new Dictionary<(int, char), string>();
		Channel('d', m.BaseColorTexture);
		Channel('n', m.NormalTexture);
		Channel('r', m.RoughnessTexture);
		Channel('m', m.MetalnessTexture);
		if (m.EmissiveEV > 0f)
		{
			Channel('e', m.EmissiveTexture);
		}
		return m.Kind switch
		{
			CustomMaterialKind.Game => CustomMeshCooker.Instance(m.GameMaterial ?? "engine\\materials\\metal_base.remt"), 
			CustomMaterialKind.Glass => CustomMeshCooker.Glass(m, 0, channels), 
			CustomMaterialKind.Multilayer => CustomMeshCooker.Multilayer(m), 
			CustomMaterialKind.Instance => FromParameters(m, texture), 
			_ => CustomMeshCooker.Standard(m, 0, channels), 
		};
		void Channel(char c, string? file)
		{
			if (file != null)
			{
				channels[(0, c)] = texture(c.ToString(), file);
			}
		}
	}

	public static CMaterialInstance FromParameters(CustomMaterial m, Func<string, string, string> texture)
	{
		CMaterialInstance cMaterialInstance = CustomMeshCooker.Instance(string.IsNullOrWhiteSpace(m.BaseMaterial) ? "engine\\materials\\metal_base.remt" : m.BaseMaterial);
		foreach (MaterialParameter item in m.Parameters.IsDefault ? ImmutableArray<MaterialParameter>.Empty : m.Parameters)
		{
			IRedType redType = Value(item, texture);
			if (redType != null)
			{
				cMaterialInstance.Values.Add(new CKeyValuePair(item.Name, redType));
			}
		}
		return cMaterialInstance;
	}

	public static IRedType? Value(MaterialParameter p, Func<string, string, string> texture)
	{
		switch (p.Type)
		{
		case MaterialParameterType.Float:
			return (CFloat)N(0);
		case MaterialParameterType.Bool:
			return (CBool)(N(0) != 0f);
		case MaterialParameterType.Color:
			return new CColor
			{
				Red = B(0),
				Green = B(1),
				Blue = B(2),
				Alpha = B(3)
			};
		case MaterialParameterType.Vector:
			return new Vector4
			{
				X = N(0),
				Y = N(1),
				Z = N(2),
				W = N(3)
			};
		case MaterialParameterType.Name:
			return (CName)p.Text;
		case MaterialParameterType.Resource:
		{
			string resourceType = p.ResourceType;
			string file = p.File;
			return Reference(resourceType, (file != null) ? texture(p.Name, file) : p.Text);
		}
		default:
			return null;
		}
		byte B(int i)
		{
			return (byte)Math.Clamp(MathF.Round(N(i)), 0f, 255f);
		}
		float N(int i)
		{
			if (i >= p.Numbers.Length)
			{
				return 0f;
			}
			return p.Numbers[i];
		}
	}

	public static IRedType? Reference(string type, string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return null;
		}
		Type type2 = typeof(CMaterialInstance).Assembly.GetType("WolvenKit.RED4.Types." + type);
		if ((object)type2 == null)
		{
			return null;
		}
		ResourcePath resourcePath = ((path.StartsWith('#') && ulong.TryParse(path.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result)) ? ((ResourcePath)result) : ((ResourcePath)path));
		try
		{
			return System.Activator.CreateInstance(typeof(CResourceReference<>).MakeGenericType(type2), resourcePath) as IRedType;
		}
		catch (ArgumentException)
		{
			return null;
		}
	}

	public static ImmutableArray<MaterialParameter> Parameters(CMaterialInstance instance, out int skipped)
	{
		ImmutableArray<MaterialParameter>.Builder builder = ImmutableArray.CreateBuilder<MaterialParameter>();
		skipped = 0;
		foreach (CKeyValuePair value in instance.Values)
		{
			string name = value.Key.ToString() ?? "";
			if (name.Length != 0 && value.Value != null)
			{
				MaterialParameter materialParameter = Parameter(name, value.Value);
				if ((object)materialParameter != null && builder.All((MaterialParameter q) => q.Name != name))
				{
					builder.Add(materialParameter);
				}
				else
				{
					skipped++;
				}
			}
		}
		return builder.ToImmutable();
	}

	public static MaterialParameter? Parameter(string name, IRedType value)
	{
		if (!(value is CFloat cFloat))
		{
			if (!(value is CBool cBool))
			{
				if (!(value is CColor cColor))
				{
					if (!(value is Vector4 vector))
					{
						if (!(value is CName cName))
						{
							if (value is IRedRef redRef)
							{
								string text = ReferenceType(value);
								if (text != null)
								{
									string resolvedText = redRef.DepotPath.GetResolvedText();
									object text2;
									if (resolvedText == null || resolvedText.Length <= 0)
									{
										ulong redHash = redRef.DepotPath.GetRedHash();
										text2 = ((redHash != 0L) ? ("#" + redHash.ToString("x16")) : "");
									}
									else
									{
										text2 = resolvedText;
									}
									MaterialParameter materialParameter =  new MaterialParameter(name, MaterialParameterType.Resource)
									{
										Text = (string)text2,
										ResourceType = text
									};
									return materialParameter;
								}
							}
							return null;
						}
						return new MaterialParameter(name, MaterialParameterType.Name)
						{
							Text = (cName.ToString() ?? "")
						};
					}
					return new MaterialParameter(name, MaterialParameterType.Vector)
					{
						Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[4] { vector.X, vector.Y, vector.Z, vector.W })
					};
				}
				return new MaterialParameter(name, MaterialParameterType.Color)
				{
					Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[4]
					{
						(int)(byte)cColor.Red,
						(int)(byte)cColor.Green,
						(int)(byte)cColor.Blue,
						(int)(byte)cColor.Alpha
					})
				};
			}
			return new MaterialParameter(name, MaterialParameterType.Bool)
			{
				Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[1] { ((bool)cBool) ? 1 : 0 })
			};
		}
		return new MaterialParameter(name, MaterialParameterType.Float)
		{
			Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[1] { cFloat })
		};
	}

	private static string? ReferenceType(IRedType value)
	{
		Type type = value.GetType();
		if (!type.IsGenericType || !(type.GetGenericTypeDefinition() == typeof(CResourceReference<>)))
		{
			return null;
		}
		return type.GenericTypeArguments[0].Name;
	}

	public static IEnumerable<OwnTexture> OwnTextures(CustomMaterial m)
	{
		CustomMaterialKind kind = m.Kind;
		if ((uint)(kind - 2) <= 1u)
		{
			yield break;
		}
		if (m.Kind == CustomMaterialKind.Instance)
		{
			foreach (MaterialParameter p in m.Parameters.IsDefault ? ImmutableArray<MaterialParameter>.Empty : m.Parameters)
			{
				string file = p.File;
				if (file != null)
				{
					yield return new OwnTexture(p.Name, file, (RgbaImage x) => x, (RgbaImage x) => TextureKindFor(p.Name, x));
				}
			}
			yield break;
		}
		if (m.Kind == CustomMaterialKind.Standard)
		{
			string baseColorTexture = m.BaseColorTexture;
			if (baseColorTexture != null)
			{
				yield return new OwnTexture("d", baseColorTexture, (RgbaImage x) => x, (RgbaImage x) => (m.AlphaCutout && x.HasAlpha()) ? TextureKind.ColorAlpha : TextureKind.Color);
			}
		}
		string normalTexture = m.NormalTexture;
		if (normalTexture != null)
		{
			yield return new OwnTexture("n", normalTexture, (RgbaImage x) => (!m.FlipNormalGreen) ? x : TextureFiles.FlipGreen(x), (RgbaImage _) => TextureKind.Normal);
		}
		if (m.Kind != CustomMaterialKind.Standard)
		{
			yield break;
		}
		string roughnessTexture = m.RoughnessTexture;
		if (roughnessTexture != null)
		{
			yield return new OwnTexture("r", roughnessTexture, (RgbaImage x) => TextureFiles.Channel(x, m.RoughnessChannel, m.InvertRoughness), (RgbaImage _) => TextureKind.Gray);
		}
		string metalnessTexture = m.MetalnessTexture;
		if (metalnessTexture != null)
		{
			yield return new OwnTexture("m", metalnessTexture, (RgbaImage x) => TextureFiles.Channel(x, m.MetalnessChannel, invert: false), (RgbaImage _) => TextureKind.Gray);
		}
		if (!(m.EmissiveEV > 0f))
		{
			yield break;
		}
		string emissiveTexture = m.EmissiveTexture;
		if (emissiveTexture != null)
		{
			yield return new OwnTexture("e", emissiveTexture, (RgbaImage x) => x, (RgbaImage _) => TextureKind.Color);
		}
	}

	public static string CustomSlot(CustomMaterial m, int index)
	{
		return CustomMeshCooker.SlotName(m, index);
	}

	public static TextureKind TextureKindFor(string parameter, RgbaImage image)
	{
		string text = parameter.ToLowerInvariant();
		if (text.Contains("normal"))
		{
			return TextureKind.Normal;
		}
		if (text.Contains("rough") || text.Contains("metal") || text.Contains("mask") || text.Contains("height") || text.Contains("occlusion") || text == "ao")
		{
			return TextureKind.Gray;
		}
		if (!image.HasAlpha())
		{
			return TextureKind.Color;
		}
		return TextureKind.ColorAlpha;
	}

	public static bool IsColorTexture(string parameterOrChannel)
	{
		string text = parameterOrChannel;
		if ((!(text == "d") && !(text == "e")) || 1 == 0)
		{
			if (parameterOrChannel.Length > 1 && !parameterOrChannel.Contains("normal", StringComparison.OrdinalIgnoreCase))
			{
				return !new string[5] { "rough", "metal", "mask", "height", "occlusion" }.Any((string k) => parameterOrChannel.Contains(k, StringComparison.OrdinalIgnoreCase));
			}
			return false;
		}
		return true;
	}
}
