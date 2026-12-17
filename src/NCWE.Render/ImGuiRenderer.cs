// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using ImGuiNET;
using Vortice;
using Vortice.D3DCompiler;
using Vortice.DXGI;
using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace NCWE.Render;

public sealed class ImGuiRenderer : IDisposable
{
	private readonly ID3D11Device _device;

	private readonly ID3D11DeviceContext _context;

	private readonly ID3D11VertexShader _vs;

	private readonly ID3D11PixelShader _ps;

	private readonly ID3D11InputLayout _layout;

	private readonly ID3D11Buffer _projection;

	private readonly ID3D11BlendState _blend;

	private readonly ID3D11RasterizerState _rasterizer;

	private readonly ID3D11DepthStencilState _depth;

	private readonly ID3D11SamplerState _sampler;

	private ID3D11Buffer? _vertices;

	private ID3D11Buffer? _indices;

	private int _vertexCapacity;

	private int _indexCapacity;

	private ID3D11ShaderResourceView? _font;

	private static readonly ushort[] LatinRanges = new ushort[12]
	{
		32, 255, 256, 383, 8192, 8303, 8364, 8364, 8592, 8703,
		9632, 9727
	};

	private static readonly nint GlyphRanges;

	private static nint _japaneseRanges;

	private const string Shader = "cbuffer Projection:register(b0) { row_major float4x4 Matrix; }\nstruct V { float2 pos:POSITION;float2 uv:TEXCOORD;float4 color:COLOR; };\nstruct P { float4 pos:SV_POSITION;float2 uv:TEXCOORD;float4 color:COLOR; };\nP VS(V v) { P o;o.pos=mul(float4(v.pos,0,1),Matrix);o.uv=v.uv;o.color=v.color;return o; }\nTexture2D image:register(t0);SamplerState sampling:register(s0);\nfloat4 PS(P p):SV_TARGET {return p.color*image.Sample(sampling,p.uv);}";

	public nint ImGuiContext { get; }

	public static string? Script { get; set; }

	public unsafe ImGuiRenderer(ID3D11Device device, ID3D11DeviceContext context)
	{
		NativeLibrary.SetDllImportResolver(typeof(ImGui).Assembly, (string name, Assembly assembly, DllImportSearchPath? path) => (!(name == "cimgui")) ? IntPtr.Zero : NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "ncwe-gizmo.dll")));
		_device = device;
		_context = context;
		ImGuiContext = ImGui.CreateContext();
		ImGui.SetCurrentContext(ImGuiContext);
		ImGuiIOPtr iO = ImGui.GetIO();
		iO.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
		iO.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
		iO.ConfigWindowsMoveFromTitleBarOnly = true;
		iO.NativePtr->IniFilename = null;
		ImGui.StyleColorsDark();
		ImGuiStylePtr style = ImGui.GetStyle();
		style.WindowRounding = 5f;
		style.FrameRounding = 4f;
		style.GrabRounding = 3f;
		style.WindowPadding = new Vector2(12f, 12f);
		style.FramePadding = new Vector2(8f, 5f);
		style.ItemSpacing = new Vector2(8f, 7f);
		style.Colors[2] = new Vector4(0.055f, 0.065f, 0.082f, 1f);
		style.Colors[24] = new Vector4(0.1f, 0.29f, 0.33f, 1f);
		style.Colors[25] = new Vector4(0.13f, 0.4f, 0.43f, 1f);
		style.Colors[21] = new Vector4(0.1f, 0.27f, 0.31f, 1f);
		style.Colors[22] = new Vector4(0.13f, 0.39f, 0.43f, 1f);
		style.Colors[18] = new Vector4(0.28f, 0.86f, 0.77f, 1f);
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile("cbuffer Projection:register(b0) { row_major float4x4 Matrix; }\nstruct V { float2 pos:POSITION;float2 uv:TEXCOORD;float4 color:COLOR; };\nstruct P { float4 pos:SV_POSITION;float2 uv:TEXCOORD;float4 color:COLOR; };\nP VS(V v) { P o;o.pos=mul(float4(v.pos,0,1),Matrix);o.uv=v.uv;o.color=v.color;return o; }\nTexture2D image:register(t0);SamplerState sampling:register(s0);\nfloat4 PS(P p):SV_TARGET {return p.color*image.Sample(sampling,p.uv);}", "VS", "NCWE.ImGui", "vs_5_0");
		ReadOnlyMemory<byte> readOnlyMemory2 = Compiler.Compile("cbuffer Projection:register(b0) { row_major float4x4 Matrix; }\nstruct V { float2 pos:POSITION;float2 uv:TEXCOORD;float4 color:COLOR; };\nstruct P { float4 pos:SV_POSITION;float2 uv:TEXCOORD;float4 color:COLOR; };\nP VS(V v) { P o;o.pos=mul(float4(v.pos,0,1),Matrix);o.uv=v.uv;o.color=v.color;return o; }\nTexture2D image:register(t0);SamplerState sampling:register(s0);\nfloat4 PS(P p):SV_TARGET {return p.color*image.Sample(sampling,p.uv);}", "PS", "NCWE.ImGui", "ps_5_0");
		_vs = device.CreateVertexShader(readOnlyMemory.Span);
		_ps = device.CreatePixelShader(readOnlyMemory2.Span);
		_layout = device.CreateInputLayout(new InputElementDescription[3]
		{
			new InputElementDescription("POSITION", 0u, Format.R32G32_Float, 0u, 0u),
			new InputElementDescription("TEXCOORD", 0u, Format.R32G32_Float, 8u, 0u),
			new InputElementDescription("COLOR", 0u, Format.R8G8B8A8_UNorm, 16u, 0u)
		}, readOnlyMemory.Span);
		_projection = device.CreateBuffer(64u, BindFlags.ConstantBuffer);
		_blend = device.CreateBlendState(BlendDescription.NonPremultiplied);
		_rasterizer = device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.None,
			ScissorEnable = true,
			DepthClipEnable = true
		});
		_depth = device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = false,
			DepthWriteMask = DepthWriteMask.Zero
		});
		_sampler = device.CreateSamplerState(SamplerDescription.LinearClamp);
		RebuildFont(1f);
	}

	private static nint Ranges(ushort[] ranges)
	{
		nint num = Marshal.AllocHGlobal(ranges.Length * 2);
		for (int i = 0; i < ranges.Length; i++)
		{
			Marshal.WriteInt16(num, i * 2, (short)ranges[i]);
		}
		return num;
	}

	private unsafe static nint JapaneseRanges(ImFontAtlasPtr fonts)
	{
		if (_japaneseRanges != 0)
		{
			return _japaneseRanges;
		}
		List<ushort> list = new List<ushort>();
		for (ushort* ptr = (ushort*)fonts.GetGlyphRangesJapanese(); *ptr != 0; ptr++)
		{
			list.Add(*ptr);
		}
		list.AddRange(LatinRanges);
		list.Add(0);
		return _japaneseRanges = Ranges(list.ToArray());
	}

	public void RebuildFont(float scale)
	{
		ImGuiIOPtr iO = ImGui.GetIO();
		iO.Fonts.Clear();
		string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
		string text = Path.Combine(fonts, "segoeui.ttf");
		nint glyph_ranges = GlyphRanges;
		if (Script == "ja")
		{
			string text2 = new string[4] { "YuGothM.ttc", "YuGothR.ttc", "meiryo.ttc", "msgothic.ttc" }.Select((string f) => Path.Combine(fonts, f)).FirstOrDefault(File.Exists);
			if (text2 != null)
			{
				text = text2;
				glyph_ranges = JapaneseRanges(iO.Fonts);
			}
		}
		if (File.Exists(text))
		{
			iO.Fonts.AddFontFromFileTTF(text, 17f * scale, new ImFontConfigPtr(IntPtr.Zero), glyph_ranges);
		}
		else
		{
			iO.Fonts.AddFontDefault();
		}
		iO.Fonts.GetTexDataAsRGBA32(out nint out_pixels, out int out_width, out int out_height);
		using ID3D11Texture2D resource = _device.CreateTexture2D(new Texture2DDescription
		{
			Width = (uint)out_width,
			Height = (uint)out_height,
			MipLevels = 1u,
			ArraySize = 1u,
			Format = Format.R8G8B8A8_UNorm,
			SampleDescription = new SampleDescription(1u, 0u),
			Usage = ResourceUsage.Immutable,
			BindFlags = BindFlags.ShaderResource
		}, new SubresourceData(out_pixels, (uint)(out_width * 4)));
		_font?.Dispose();
		_font = _device.CreateShaderResourceView(resource);
		iO.Fonts.SetTexID(_font.NativePointer);
		iO.Fonts.ClearTexData();
	}

	public void NewFrame(int width, int height, float dt)
	{
		ImGui.SetCurrentContext(ImGuiContext);
		ImGuiIOPtr iO = ImGui.GetIO();
		iO.DisplaySize = new Vector2(width, height);
		iO.DisplayFramebufferScale = Vector2.One;
		iO.DeltaTime = Math.Clamp(dt, 0.001f, 0.1f);
		ImGui.NewFrame();
	}

	public unsafe void Render(ImDrawDataPtr data, ID3D11ShaderResourceView? scene)
	{
		if (data.TotalVtxCount == 0 || data.DisplaySize.X <= 0f || data.DisplaySize.Y <= 0f)
		{
			return;
		}
		if (data.TotalVtxCount > _vertexCapacity)
		{
			_vertices?.Dispose();
			_vertexCapacity = data.TotalVtxCount + 5000;
			_vertices = _device.CreateBuffer((uint)(_vertexCapacity * 20), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
		}
		if (data.TotalIdxCount > _indexCapacity)
		{
			_indices?.Dispose();
			_indexCapacity = data.TotalIdxCount + 10000;
			_indices = _device.CreateBuffer((uint)(_indexCapacity * 2), BindFlags.IndexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
		}
		MappedSubresource mappedSubresource = _context.Map(_vertices, 0u, MapMode.WriteDiscard);
		MappedSubresource mappedSubresource2 = _context.Map(_indices, 0u, MapMode.WriteDiscard);
		try
		{
			byte* ptr = (byte*)mappedSubresource.DataPointer;
			byte* ptr2 = (byte*)mappedSubresource2.DataPointer;
			for (int i = 0; i < data.CmdListsCount; i++)
			{
				ImDrawListPtr imDrawListPtr = data.CmdLists[i];
				int num = imDrawListPtr.VtxBuffer.Size * 20;
				int num2 = imDrawListPtr.IdxBuffer.Size * 2;
				Buffer.MemoryCopy((void*)imDrawListPtr.VtxBuffer.Data, ptr, num, num);
				Buffer.MemoryCopy((void*)imDrawListPtr.IdxBuffer.Data, ptr2, num2, num2);
				ptr += num;
				ptr2 += num2;
			}
		}
		finally
		{
			_context.Unmap(_vertices, 0u);
			_context.Unmap(_indices, 0u);
		}
		float x = data.DisplayPos.X;
		float num3 = x + data.DisplaySize.X;
		float y = data.DisplayPos.Y;
		float num4 = y + data.DisplaySize.Y;
		Matrix4x4 value = new Matrix4x4(2f / (num3 - x), 0f, 0f, 0f, 0f, 2f / (y - num4), 0f, 0f, 0f, 0f, 0.5f, 0f, (num3 + x) / (x - num3), (y + num4) / (num4 - y), 0.5f, 1f);
		_context.UpdateSubresource(in value, _projection);
		Setup(data.DisplaySize);
		int num5 = 0;
		int num6 = 0;
		for (int j = 0; j < data.CmdListsCount; j++)
		{
			ImDrawListPtr imDrawListPtr2 = data.CmdLists[j];
			for (int k = 0; k < imDrawListPtr2.CmdBuffer.Size; k++)
			{
				ImDrawCmdPtr imDrawCmdPtr = imDrawListPtr2.CmdBuffer[k];
				if (imDrawCmdPtr.UserCallback != 0)
				{
					if (imDrawCmdPtr.UserCallback == -8)
					{
						Setup(data.DisplaySize);
					}
					continue;
				}
				int num7 = Math.Max(0, (int)(imDrawCmdPtr.ClipRect.X - x));
				int num8 = Math.Max(0, (int)(imDrawCmdPtr.ClipRect.Y - y));
				int num9 = Math.Min((int)data.DisplaySize.X, (int)(imDrawCmdPtr.ClipRect.Z - x));
				int num10 = Math.Min((int)data.DisplaySize.Y, (int)(imDrawCmdPtr.ClipRect.W - y));
				if (num9 > num7 && num10 > num8)
				{
					ID3D11ShaderResourceView iD3D11ShaderResourceView = (((object)scene != null && imDrawCmdPtr.TextureId == scene.NativePointer) ? scene : _font);
					if ((object)iD3D11ShaderResourceView != null)
					{
						_context.RSSetScissorRect(new RawRect(num7, num8, num9, num10));
						_context.PSSetShaderResource(0u, iD3D11ShaderResourceView);
						_context.DrawIndexed(imDrawCmdPtr.ElemCount, imDrawCmdPtr.IdxOffset + (uint)num6, (int)imDrawCmdPtr.VtxOffset + num5);
					}
				}
			}
			num5 += imDrawListPtr2.VtxBuffer.Size;
			num6 += imDrawListPtr2.IdxBuffer.Size;
		}
	}

	private void Setup(Vector2 size)
	{
		_context.RSSetViewport(0f, 0f, size.X, size.Y);
		_context.RSSetState(_rasterizer);
		_context.OMSetBlendState(_blend);
		_context.OMSetDepthStencilState(_depth);
		_context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		_context.IASetInputLayout(_layout);
		_context.IASetVertexBuffer(0u, _vertices, 20u);
		_context.IASetIndexBuffer(_indices, Format.R16_UInt, 0u);
		_context.VSSetShader(_vs);
		_context.VSSetConstantBuffer(0u, _projection);
		_context.PSSetShader(_ps);
		_context.PSSetSampler(0u, _sampler);
	}

	public void Dispose()
	{
		_vertices?.Dispose();
		_indices?.Dispose();
		_font?.Dispose();
		_vs.Dispose();
		_ps.Dispose();
		_layout.Dispose();
		_projection.Dispose();
		_blend.Dispose();
		_rasterizer.Dispose();
		_depth.Dispose();
		_sampler.Dispose();
		ImGui.DestroyContext(ImGuiContext);
	}

	static ImGuiRenderer()
	{
		ushort[] latinRanges = LatinRanges;
		int num = 0;
		ushort[] array = new ushort[1 + latinRanges.Length];
		ReadOnlySpan<ushort> readOnlySpan = new ReadOnlySpan<ushort>(latinRanges);
		readOnlySpan.CopyTo(new Span<ushort>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		array[num] = 0;
		GlyphRanges = Ranges(array);
	}
}
