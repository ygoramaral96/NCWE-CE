// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace NCWE.Core.Navigation;

public sealed class NavTile
{
	private ref struct Reader(ReadOnlySpan<byte> data)
	{
		private readonly ReadOnlySpan<byte> _data = data;

		private int _at = 0;

		public void Skip(int bytes)
		{
			_at += bytes;
		}

		public int Int()
		{
			ReadOnlySpan<byte> data = _data;
			int result = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(_at));
			_at += 4;
			return result;
		}

		public ushort Short()
		{
			ReadOnlySpan<byte> data = _data;
			ushort result = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(_at));
			_at += 2;
			return result;
		}

		public ulong Long()
		{
			ReadOnlySpan<byte> data = _data;
			ulong result = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(_at));
			_at += 8;
			return result;
		}

		public byte Byte()
		{
			return _data[_at++];
		}

		public float Float()
		{
			ReadOnlySpan<byte> data = _data;
			float result = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(_at));
			_at += 4;
			return result;
		}

		public Vector3 Point()
		{
			float x = Float();
			float z = Float();
			float y = Float();
			return new Vector3(x, y, z);
		}
	}

	private ref struct Writer(Span<byte> data)
	{
		private readonly Span<byte> _data = data;

		private int _at = 0;

		public void Skip(int bytes)
		{
			_at += bytes;
		}

		public void Int(int v)
		{
			Span<byte> data = _data;
			BinaryPrimitives.WriteInt32LittleEndian(data.Slice(_at), v);
			_at += 4;
		}

		public void Short(ushort v)
		{
			Span<byte> data = _data;
			BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(_at), v);
			_at += 2;
		}

		public void Long(ulong v)
		{
			Span<byte> data = _data;
			BinaryPrimitives.WriteUInt64LittleEndian(data.Slice(_at), v);
			_at += 8;
		}

		public void Byte(byte v)
		{
			_data[_at++] = v;
		}

		public void Float(float v)
		{
			Span<byte> data = _data;
			BinaryPrimitives.WriteSingleLittleEndian(data.Slice(_at), v);
			_at += 4;
		}

		public void Point(Vector3 v)
		{
			Float(v.X);
			Float(v.Z);
			Float(v.Y);
		}
	}

	public const int Magic = 1145979222;

	public const int Version = 8;

	public const float Size = 32.4f;

	public const float CellSize = 0.1f;

	public const float CellHeight = 0.3f;

	public const int Cells = 324;

	public const int PerBlock = 5;

	public const float BlockSize = 162f;

	public const ushort BorderEdge = 32768;

	public const int East = 0;

	public const int North = 2;

	public const int West = 4;

	public const int South = 6;

	public const ushort DefaultFlags = 3;

	public int X;

	public int Y;

	public int Layer;

	public uint UserId;

	public float AgentHeight;

	public float AgentRadius;

	public float AgentClimb;

	public Vector3 Minimum;

	public Vector3 Maximum;

	public float BvQuantFactor = 10f;

	public int LinkCapacity;

	public Vector3[] Vertices = Array.Empty<Vector3>();

	public NavPoly[] Polys = Array.Empty<NavPoly>();

	public int FirstLinkPoly;

	public NavBvNode[] Tree = Array.Empty<NavBvNode>();

	public NavOffMeshLink[] Links = Array.Empty<NavOffMeshLink>();

	public NavDetail[]? Details;

	public Vector3[] DetailVertices = Array.Empty<Vector3>();

	public uint[] DetailTriangles = Array.Empty<uint>();

	private const uint PlainTriangle = 352452864u;

	private const int HeaderSize = 100;

	private const int PolySize = 20;

	private const int LinkSize = 16;

	private const int DetailSize = 12;

	private const int NodeSize = 16;

	private const int OffMeshSize = 40;

	public int GroundCount => FirstLinkPoly;

	public NavAgent Agent
	{
		get
		{
			if (!(AgentRadius > 1f))
			{
				return NavAgent.Human;
			}
			return NavAgent.Vehicle;
		}
	}

	public static int Block(int tile)
	{
		return (int)Math.Floor((double)tile / 5.0);
	}

	public static float Edge(int tile)
	{
		int num = Block(tile);
		return (float)num * 162f + (float)(tile - num * 5) * 32.4f;
	}

	public static float FarEdge(int tile)
	{
		return Edge(tile) + 32.4f;
	}

	public static (int X, int Y) At(float x, float y)
	{
		return (X: (int)MathF.Floor(x / 32.4f), Y: (int)MathF.Floor(y / 32.4f));
	}

	public static bool IsTile(ReadOnlySpan<byte> data)
	{
		if (data.Length >= 100 && BinaryPrimitives.ReadInt32LittleEndian(data) == 1145979222)
		{
			return BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4)) == 8;
		}
		return false;
	}

	public static NavTile Read(ReadOnlySpan<byte> data)
	{
		if (!IsTile(data))
		{
			throw new InvalidDataException("Not a navigation tile of the game (DNAV version 8).");
		}
		Reader reader = new Reader(data);
		reader.Skip(8);
		NavTile navTile = new NavTile
		{
			X = reader.Int(),
			Y = reader.Int(),
			Layer = reader.Int(),
			UserId = (uint)reader.Int()
		};
		int num = reader.Int();
		int num2 = reader.Int();
		navTile.LinkCapacity = reader.Int();
		int num3 = reader.Int();
		int num4 = reader.Int();
		int num5 = reader.Int();
		int num6 = reader.Int();
		int num7 = reader.Int();
		navTile.FirstLinkPoly = reader.Int();
		navTile.AgentHeight = reader.Float();
		navTile.AgentRadius = reader.Float();
		navTile.AgentClimb = reader.Float();
		navTile.Minimum = reader.Point();
		navTile.Maximum = reader.Point();
		navTile.BvQuantFactor = reader.Float();
		long num8 = 100 + 12L * (long)num2 + 20L * (long)num + 16L * (long)navTile.LinkCapacity + 12L * (long)num3 + 12L * (long)num4 + 4L * (long)num5 + 16L * (long)num6 + 40L * (long)num7;
		if (num < 0 || num2 < 0 || navTile.LinkCapacity < 0 || num3 != num - num7 || num5 < num3 || num8 != data.Length)
		{
			throw new InvalidDataException($"Navigation tile ({navTile.X}; {navTile.Y}): unexpected layout ({data.Length} bytes for {num8}).");
		}
		navTile.Vertices = new Vector3[num2];
		for (int i = 0; i < num2; i++)
		{
			navTile.Vertices[i] = reader.Point();
		}
		navTile.Polys = new NavPoly[num];
		for (int j = 0; j < num; j++)
		{
			reader.Skip(4);
			ushort a = reader.Short();
			ushort b = reader.Short();
			ushort c = reader.Short();
			ushort neighbourA = reader.Short();
			ushort neighbourB = reader.Short();
			ushort neighbourC = reader.Short();
			ushort flags = reader.Short();
			byte vertexCount = reader.Byte();
			byte b2 = reader.Byte();
			navTile.Polys[j] = new NavPoly(a, b, c, neighbourA, neighbourB, neighbourC, flags, vertexCount, (NavArea)(b2 & 0x3F), (NavPolyKind)(b2 >> 6));
		}
		reader.Skip(16 * navTile.LinkCapacity);
		NavDetail[] array = new NavDetail[num3];
		bool flag = num4 == 0 && num5 == num3;
		for (int k = 0; k < num3; k++)
		{
			array[k] = new NavDetail((uint)reader.Int(), (uint)reader.Int(), reader.Byte(), reader.Byte(), reader.Short());
			flag &= array[k] == new NavDetail(0u, (uint)k, 0, 1, 0);
		}
		navTile.DetailVertices = new Vector3[num4];
		for (int l = 0; l < num4; l++)
		{
			navTile.DetailVertices[l] = reader.Point();
		}
		navTile.DetailTriangles = new uint[num5];
		for (int m = 0; m < num5; m++)
		{
			navTile.DetailTriangles[m] = (uint)reader.Int();
			flag &= navTile.DetailTriangles[m] == 352452864;
		}
		if (flag)
		{
			navTile.DetailTriangles = Array.Empty<uint>();
		}
		else
		{
			navTile.Details = array;
		}
		navTile.Tree = new NavBvNode[num6];
		for (int n = 0; n < num6; n++)
		{
			navTile.Tree[n] = new NavBvNode(reader.Short(), reader.Short(), reader.Short(), reader.Short(), reader.Short(), reader.Short(), reader.Int());
		}
		navTile.Links = new NavOffMeshLink[num7];
		for (int num9 = 0; num9 < num7; num9++)
		{
			Vector3 start = reader.Point();
			Vector3 end = reader.Point();
			navTile.Links[num9] = new NavOffMeshLink(start, end, reader.Float(), reader.Short(), reader.Byte(), reader.Byte(), reader.Long());
		}
		return navTile;
	}

	public byte[] Write()
	{
		int groundCount = GroundCount;
		int num = Links.Length;
		if (Polys.Length != groundCount + num)
		{
			throw new InvalidOperationException("A navigation tile's links must be its last polygons.");
		}
		if (Details != null && Details.Length != groundCount)
		{
			throw new InvalidOperationException("A navigation tile needs one detail mesh per ground polygon.");
		}
		int num2 = ((Details == null) ? groundCount : DetailTriangles.Length);
		int num3 = ((Details != null) ? DetailVertices.Length : 0);
		byte[] array = new byte[100 + 12 * Vertices.Length + 20 * Polys.Length + 16 * LinkCapacity + 12 * groundCount + 12 * num3 + 4 * num2 + 16 * Tree.Length + 40 * num];
		Writer writer = new Writer(array);
		writer.Int(1145979222);
		writer.Int(8);
		writer.Int(X);
		writer.Int(Y);
		writer.Int(Layer);
		writer.Int((int)UserId);
		writer.Int(Polys.Length);
		writer.Int(Vertices.Length);
		writer.Int(LinkCapacity);
		writer.Int(groundCount);
		writer.Int(num3);
		writer.Int(num2);
		writer.Int(Tree.Length);
		writer.Int(num);
		writer.Int(FirstLinkPoly);
		writer.Float(AgentHeight);
		writer.Float(AgentRadius);
		writer.Float(AgentClimb);
		writer.Point(Minimum);
		writer.Point(Maximum);
		writer.Float(BvQuantFactor);
		Vector3[] vertices = Vertices;
		foreach (Vector3 v in vertices)
		{
			writer.Point(v);
		}
		NavPoly[] polys = Polys;
		for (int i = 0; i < polys.Length; i++)
		{
			NavPoly navPoly = polys[i];
			writer.Int(0);
			writer.Short(navPoly.A);
			writer.Short(navPoly.B);
			writer.Short(navPoly.C);
			writer.Short(navPoly.NeighbourA);
			writer.Short(navPoly.NeighbourB);
			writer.Short(navPoly.NeighbourC);
			writer.Short(navPoly.Flags);
			writer.Byte(navPoly.VertexCount);
			writer.Byte((byte)((uint)(navPoly.Area & (NavArea)0x3F) | ((uint)navPoly.Kind << 6)));
		}
		writer.Skip(16 * LinkCapacity);
		if (Details == null)
		{
			for (int j = 0; j < groundCount; j++)
			{
				writer.Int(0);
				writer.Int(j);
				writer.Byte(0);
				writer.Byte(1);
				writer.Skip(2);
			}
			for (int k = 0; k < groundCount; k++)
			{
				writer.Int(352452864);
			}
		}
		else
		{
			NavDetail[] details = Details;
			for (int i = 0; i < details.Length; i++)
			{
				NavDetail navDetail = details[i];
				writer.Int((int)navDetail.VertexBase);
				writer.Int((int)navDetail.TriangleBase);
				writer.Byte(navDetail.VertexCount);
				writer.Byte(navDetail.TriangleCount);
				writer.Short(navDetail.Rest);
			}
			vertices = DetailVertices;
			foreach (Vector3 v2 in vertices)
			{
				writer.Point(v2);
			}
			uint[] detailTriangles = DetailTriangles;
			foreach (uint v3 in detailTriangles)
			{
				writer.Int((int)v3);
			}
		}
		NavBvNode[] tree = Tree;
		for (int i = 0; i < tree.Length; i++)
		{
			NavBvNode navBvNode = tree[i];
			writer.Short(navBvNode.MinX);
			writer.Short(navBvNode.MinUp);
			writer.Short(navBvNode.MinY);
			writer.Short(navBvNode.MaxX);
			writer.Short(navBvNode.MaxUp);
			writer.Short(navBvNode.MaxY);
			writer.Int(navBvNode.Index);
		}
		NavOffMeshLink[] links = Links;
		for (int i = 0; i < links.Length; i++)
		{
			NavOffMeshLink navOffMeshLink = links[i];
			writer.Point(navOffMeshLink.Start);
			writer.Point(navOffMeshLink.End);
			writer.Float(navOffMeshLink.Radius);
			writer.Short(navOffMeshLink.Poly);
			writer.Byte(navOffMeshLink.Flags);
			writer.Byte(navOffMeshLink.Side);
			writer.Long(navOffMeshLink.Id);
		}
		return array;
	}
}
