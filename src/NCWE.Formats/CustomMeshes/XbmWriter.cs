// SPDX-License-Identifier: GPL-3.0-only
using System;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.CustomMeshes;

public static class XbmWriter
{
	public static byte[] Write(RgbaImage image, TextureKind kind, CompressionQuality quality = CompressionQuality.Balanced)
	{
		return CustomCr2w.Write(Build(image, kind, quality));
	}

	public static CBitmapTexture Build(RgbaImage image, TextureKind kind, CompressionQuality quality = CompressionQuality.Balanced)
	{
		if (image.Width % 4 != 0 || image.Height % 4 != 0)
		{
			throw new ArgumentException("Texture sides must be multiples of 4.");
		}
		(CompressionFormat, Enums.ETextureCompression, Enums.GpuWrapApieTextureGroup, bool, int) tuple = kind switch
		{
			TextureKind.Color => (CompressionFormat.Bc1, Enums.ETextureCompression.TCM_DXTNoAlpha, Enums.GpuWrapApieTextureGroup.TEXG_Generic_Color, true, 8), 
			TextureKind.ColorAlpha => (CompressionFormat.Bc7, Enums.ETextureCompression.TCM_QualityColor, Enums.GpuWrapApieTextureGroup.TEXG_Generic_Color, true, 16), 
			TextureKind.Normal => (CompressionFormat.Bc5, Enums.ETextureCompression.TCM_Normalmap, Enums.GpuWrapApieTextureGroup.TEXG_Generic_Normal, false, 16), 
			_ => (CompressionFormat.Bc4, Enums.ETextureCompression.TCM_QualityR, Enums.GpuWrapApieTextureGroup.TEXG_Generic_Grayscale, false, 8), 
		};
		CompressionFormat item = tuple.Item1;
		Enums.ETextureCompression item2 = tuple.Item2;
		Enums.GpuWrapApieTextureGroup item3 = tuple.Item3;
		bool item4 = tuple.Item4;
		int item5 = tuple.Item5;
		BcEncoder bcEncoder = new BcEncoder(item);
		bcEncoder.OutputOptions.GenerateMipMaps = true;
		bcEncoder.OutputOptions.MaxMipMapLevel = -1;
		bcEncoder.OutputOptions.Quality = quality;
		byte[][] array = bcEncoder.EncodeToRawBytes(TextureFiles.FlipRows(image).Pixels, image.Width, image.Height, PixelFormat.Rgba32);
		rendRenderTextureBlobPC rendRenderTextureBlobPC2 = new rendRenderTextureBlobPC();
		rendRenderTextureBlobHeader header = rendRenderTextureBlobPC2.Header;
		header.Version = 2u;
		header.Flags = 1u;
		header.SizeInfo.Width = (ushort)image.Width;
		header.SizeInfo.Height = (ushort)image.Height;
		header.SizeInfo.Depth = (ushort)1;
		header.TextureInfo.Type = Enums.GpuWrapApieTextureType.TEXTYPE_2D;
		header.TextureInfo.DataAlignment = 8u;
		header.TextureInfo.MipCount = (byte)array.Length;
		header.TextureInfo.SliceCount = (ushort)1;
		uint num = 0u;
		for (int i = 0; i < array.Length; i++)
		{
			int num2 = Math.Max(1, image.Width >> i);
			uint num3 = (uint)(Math.Max(1, (num2 + 3) / 4) * item5);
			rendRenderTextureBlobMipMapInfo rendRenderTextureBlobMipMapInfo2 = new rendRenderTextureBlobMipMapInfo();
			rendRenderTextureBlobMipMapInfo2.Layout.RowPitch = num3;
			rendRenderTextureBlobMipMapInfo2.Layout.SlicePitch = (uint)array[i].Length;
			rendRenderTextureBlobMipMapInfo2.Placement.Offset = num;
			rendRenderTextureBlobMipMapInfo2.Placement.Size = (uint)array[i].Length;
			header.MipMapInfo.Add(rendRenderTextureBlobMipMapInfo2);
			num += (uint)array[i].Length;
		}
		header.TextureInfo.TextureDataSize = num;
		header.TextureInfo.SliceSize = num;
		byte[] array2 = new byte[num];
		int num4 = 0;
		byte[][] array3 = array;
		foreach (byte[] array4 in array3)
		{
			array4.CopyTo(array2, num4);
			num4 += array4.Length;
		}
		SerializationDeferredDataBuffer serializationDeferredDataBuffer = new SerializationDeferredDataBuffer(array2);
		serializationDeferredDataBuffer.Buffer.Flags = 131072u;
		rendRenderTextureBlobPC2.TextureData = serializationDeferredDataBuffer;
		return new CBitmapTexture
		{
			CookingPlatform = Enums.ECookingPlatform.PLATFORM_PC,
			Width = (uint)image.Width,
			Height = (uint)image.Height,
			Depth = 1u,
			HistBiasMulCoef = new Vector3
			{
				X = 1f,
				Y = 1f,
				Z = 1f
			},
			HistBiasAddCoef = new Vector3
			{
				X = 0f,
				Y = 0f,
				Z = 0f
			},
			Setup = 
			{
				Group = item3,
				RawFormat = ((kind != TextureKind.Gray) ? Enums.ETextureRawFormat.TRF_TrueColor : Enums.ETextureRawFormat.TRF_Grayscale),
				Compression = item2,
				IsGamma = item4,
				IsStreamable = true,
				HasMipchain = (array.Length > 1),
				AllowTextureDowngrade = true
			},
			RenderTextureResource = 
			{
				RenderResourceBlobPC = new CHandle<IRenderResourceBlob>(rendRenderTextureBlobPC2)
			}
		};
	}
}
