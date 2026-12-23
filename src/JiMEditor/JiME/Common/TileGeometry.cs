using System;
using System.Collections.Generic;
using System.Linq;

namespace JiME
{
	/// <summary>
	/// Which hexes a placed tile covers, following how the Tile Block editor draws it. A hex is a lattice
	/// point (column, row), 48 units per column and half a hex height per row. A tile's position is the
	/// canvas point of lattice (0,0) in its unrotated shape; angle turns it clockwise about its first hex.
	/// </summary>
	public static class TileGeometry
	{
		public const double Column = 48d, Row = 27.7128128d;

		static readonly (int C, int R)[] Neighbours = [(0, -2), (1, -1), (1, 1), (0, 2), (-1, 1), (-1, -1)];

		/// <summary>The tile's hexes before rotation, root first. Empty if the tile has no shape data.</summary>
		public static (int C, int R)[] Shape( BaseTile tile )
		{
			var dictionary = tile.tileSide == "A" ? Utils.tileDictionary : Utils.tileDictionaryB;
			return dictionary.TryGetValue( tile.idNumber, out var data )
				? BaseTileData.ExtractCoords( data.coords ).Select( v => ((int)v.X, (int)v.Y) ).ToArray()
				: [];
		}

		/// <summary>Offsets from the root hex after turning clockwise by <paramref name="steps"/> sixths.</summary>
		public static (int C, int R)[] Turned( (int C, int R)[] shape, int steps ) =>
			shape.Select( hex =>
			{
				int q = hex.C - shape[0].C, r = (hex.R - shape[0].R - q) / 2;
				for ( var i = 0; i < steps; i++ )
					(q, r) = (-r, q + r);
				return (q, 2 * r + q);
			} ).ToArray();

		/// <summary>Canvas lattice points covered by a placed tile.</summary>
		public static (int C, int R)[] Cells( BaseTile tile )
		{
			var shape = Shape( tile );
			if ( shape.Length == 0 )
				return [];
			var steps = ((int)Math.Round( tile.angle / 60d ) % 6 + 6) % 6;
			int column = (int)Math.Round( tile.position.X / Column ) + shape[0].C;
			int row = (int)Math.Round( tile.position.Y / Row ) + shape[0].R;
			return Turned( shape, steps ).Select( o => (column + o.C, row + o.R) ).ToArray();
		}

		public static int SharedEdges( IEnumerable<(int C, int R)> cells, HashSet<(int C, int R)> others ) =>
			cells.Sum( c => Neighbours.Count( n => others.Contains( (c.C + n.C, c.R + n.R) ) ) );

		/// <summary>Tiles that cover a hex another tile in the list also covers.</summary>
		public static List<T> Overlapping<T>( IReadOnlyList<T> tiles ) where T : BaseTile
		{
			var cells = tiles.Select( t => Cells( t ) ).ToList();
			return tiles.Where( ( _, i ) => cells.Where( ( _, j ) => j != i ).Any( other => other.Intersect( cells[i] ).Any() ) ).ToList();
		}

		/// <summary>Tiles not joined, directly or through other tiles, to the largest connected group.</summary>
		public static List<T> Detached<T>( IReadOnlyList<T> tiles ) where T : BaseTile
		{
			var remaining = tiles.Select( t => (Tile: t, Cells: Cells( t )) ).Where( t => t.Cells.Length > 0 ).ToList();
			var groups = new List<List<T>>();
			while ( remaining.Count > 0 )
			{
				var group = new List<T> { remaining[0].Tile };
				var covered = remaining[0].Cells.ToHashSet();
				remaining.RemoveAt( 0 );
				int next;
				while ( (next = remaining.FindIndex( t => SharedEdges( t.Cells, covered ) > 0 || t.Cells.Any( covered.Contains ) )) >= 0 )
				{
					group.Add( remaining[next].Tile );
					covered.UnionWith( remaining[next].Cells );
					remaining.RemoveAt( next );
				}
				groups.Add( group );
			}
			// OrderByDescending is stable, so a tie keeps the group holding the earlier tile.
			return groups.OrderByDescending( g => g.Count ).Skip( 1 ).SelectMany( g => g ).ToList();
		}
	}
}
