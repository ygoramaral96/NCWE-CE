// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.CustomMeshes;

public static class XbmReader
{
	public static RgbaImage? Decode(byte[] xbm, int maximum = 4096)
	{
		using CR2WFile cR2WFile = CustomCr2w.Read(xbm);
		return (cR2WFile.RootChunk is CBitmapTexture texture) ? Decode(texture, maximum) : null;
	}

	public static RgbaImage? Decode(CBitmapTexture texture, int maximum = 4096)
	{
		if (!(texture.RenderTextureResource.RenderResourceBlobPC.Chunk is rendRenderTextureBlobPC { Header: var header } rendRenderTextureBlobPC2))
		{
			return null;
		}
		int num = (ushort)header.SizeInfo.Width;
		int num2 = (ushort)header.SizeInfo.Height;
		int count = header.MipMapInfo.Count;
		if (num <= 0 || num2 <= 0 || count == 0)
		{
			return null;
		}
		int i;
		for (i = 0; i + 1 < count && Math.Max(num >> i, num2 >> i) > maximum; i++)
		{
		}
		int num3 = Math.Max(1, num >> i);
		int num4 = Math.Max(1, num2 >> i);
		rendRenderTextureBlobMipMapInfo rendRenderTextureBlobMipMapInfo2 = header.MipMapInfo[i];
		Memory<byte> memory = rendRenderTextureBlobPC2.TextureData.Buffer.GetBytes().AsMemory((int)(uint)rendRenderTextureBlobMipMapInfo2.Placement.Offset, (int)(uint)rendRenderTextureBlobMipMapInfo2.Placement.Size);
		CompressionFormat? compressionFormat;
		switch ((Enums.ETextureCompression)texture.Setup.Compression)
		{
		case Enums.ETextureCompression.TCM_DXTNoAlpha:
			compressionFormat = CompressionFormat.Bc1;
			break;
		case Enums.ETextureCompression.TCM_DXTAlpha:
		case Enums.ETextureCompression.TCM_DXTAlphaLinear:
			compressionFormat = CompressionFormat.Bc3;
			break;
		case Enums.ETextureCompression.TCM_QualityR:
			compressionFormat = CompressionFormat.Bc4;
			break;
		case Enums.ETextureCompression.TCM_Normalmap:
		case Enums.ETextureCompression.TCM_QualityRG:
		case Enums.ETextureCompression.TCM_Normals:
			compressionFormat = CompressionFormat.Bc5;
			break;
		case Enums.ETextureCompression.TCM_QualityColor:
			compressionFormat = CompressionFormat.Bc7;
			break;
		case Enums.ETextureCompression.TCM_None:
			compressionFormat = null;
			break;
		default:
			throw new NotSupportedException("Texture compression not supported: " + texture.Setup.Compression);
		}
		CompressionFormat? compressionFormat2 = compressionFormat;
		byte[] array = new byte[num3 * num4 * 4];
		if (compressionFormat2.HasValue)
		{
			CompressionFormat valueOrDefault = compressionFormat2.GetValueOrDefault();
			ColorRgba32[] array2 = new BcDecoder().DecodeRaw(new MemoryStream(memory.ToArray()), num3, num4, valueOrDefault);
			for (int j = 0; j < array2.Length && j * 4 + 3 < array.Length; j++)
			{
				array[j * 4] = array2[j].r;
				array[j * 4 + 1] = array2[j].g;
				array[j * 4 + 2] = array2[j].b;
				array[j * 4 + 3] = array2[j].a;
			}
		}
		else if ((Enums.ETextureRawFormat)texture.Setup.RawFormat == Enums.ETextureRawFormat.TRF_Grayscale)
		{
			for (int k = 0; k < num3 * num4; k++)
			{
				array[k * 4] = (array[k * 4 + 1] = (array[k * 4 + 2] = memory.Span[k]));
				array[k * 4 + 3] = byte.MaxValue;
			}
		}
		else
		{
			memory.Span.Slice(0, array.Length).CopyTo(array);
		}
		return TextureFiles.FlipRows(new RgbaImage(num3, num4, array));
	}
}
