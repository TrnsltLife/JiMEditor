using System;
using System.Collections.Generic;
using System.Linq;
using JiME;

namespace JiMEditor.Cli;

/// <summary>Chooses where tiles and tokens go. The geometry itself is the editor's <see cref="TileGeometry"/>.</summary>
public static class TileLayout
{
	const double Column = TileGeometry.Column, Row = TileGeometry.Row;
	const int CanvasColumns = 19, CanvasRows = 26;

	static (int C, int R)[] Shape( BaseTile tile )
	{
		var shape = TileGeometry.Shape( tile );
		return shape.Length > 0 ? shape : throw new CliException( $"No shape data for tile {tile.idNumber}{tile.tileSide}" );
	}

	// A battle map is up to two 400x400 squares side by side, each with 3 by 3 spaces.
	static readonly Vector2[] SquarePlaces = [new( 75, 150 ), new( 475, 150 )];

	public static bool IsSquarePlace( double x, double y ) => SquarePlaces.Any( p => p.X == x && p.Y == y );

	public static void PlaceSquare( BaseTile tile, IReadOnlyList<BaseTile> placed )
	{
		tile.position = SquarePlaces.Where( p => placed.All( t => t.position.X != p.X || t.position.Y != p.Y ) ).Cast<Vector2?>().FirstOrDefault()
			?? throw new CliException( "A battle map holds two tiles" );
		tile.angle = 0;
	}

	// A battle tile is 512 units across in token positions, so each space is a third of that.
	const double SquareSpaceSize = 512 / 3d;

	/// <summary>
	/// Width and height of a token on a battle tile, in position units: the shapes the editor draws,
	/// at its 0.8 scale on a 400 pixel tile.
	/// </summary>
	public static (double Width, double Height) SquareTokenSize( TokenType type, TerrainType terrain )
	{
		var (width, height) = type != TokenType.Terrain ? (50, 50) : terrain switch
		{
			TerrainType.Barrels or TerrainType.Barricade or TerrainType.Chest or TerrainType.Elevation or TerrainType.Log or TerrainType.Table => (62, 140),
			TerrainType.Fence or TerrainType.Stream or TerrainType.Trench or TerrainType.Wall => (27, 170),
			TerrainType.Boulder or TerrainType.Bush or TerrainType.FirePit or TerrainType.Rubble or TerrainType.Statue or TerrainType.Web => (74, 74),
			TerrainType.Fountain or TerrainType.Mist or TerrainType.Pit or TerrainType.Pond => (150, 150),
			_ => (50, 50),
		};
		return (width * 1.024, height * 1.024);
	}

	/// <summary>Saved positions are top-left corners; this gives the one that centres the token on a point.</summary>
	static Vector2 CentredOn( double x, double y, Token token )
	{
		var (width, height) = SquareTokenSize( token.tokenType, token.terrainType );
		return new Vector2( Math.Round( x - width / 2, 1 ), Math.Round( y - height / 2, 1 ) );
	}

	/// <summary>Column and row are 1 to 3.</summary>
	public static Vector2 SquareSpace( int column, int row, Token token ) =>
		CentredOn( SquareSpaceSize * (column - 0.5), SquareSpaceSize * (row - 0.5), token );

	/// <summary>The middle of one side of a space, and the angle that lays a wall along it.</summary>
	public static (Vector2 Position, double Angle) SquareEdge( int column, int row, string side, Token token )
	{
		var (dx, dy) = side switch { "left" => (-0.5, 0d), "right" => (0.5, 0d), "top" => (0d, -0.5), _ => (0d, 0.5) };
		return (CentredOn( SquareSpaceSize * (column - 0.5 + dx), SquareSpaceSize * (row - 0.5 + dy), token ), dx == 0 ? 90 : 0);
	}

	public static void SetRoot( BaseTile tile )
	{
		var root = Shape( tile )[0];
		tile.pathRoot = new Vector2( root.C, root.R );
	}

	/// <summary>
	/// Puts a tile against the ones already in the block without overlapping, preferring the spot and
	/// rotation that share the most edges and keep the map compact.
	/// </summary>
	public static void Place( BaseTile tile, IReadOnlyList<BaseTile> placed )
	{
		SetRoot( tile );
		var shape = Shape( tile );
		var taken = placed.SelectMany( TileGeometry.Cells ).ToHashSet();
		double centreC = taken.Count == 0 ? CanvasColumns / 2d : taken.Average( c => c.C );
		double centreR = taken.Count == 0 ? CanvasRows / 2d : taken.Average( c => c.R );
		// The editor's lattice: every hex has the same column+row parity.
		var parity = taken.Count == 0 ? 0 : (taken.First().C + taken.First().R) & 1;

		var best = (Edges: -1, Distance: double.MaxValue, Column: 0, Row: 0, Steps: 0);
		for ( var steps = 0; steps < (taken.Count == 0 ? 1 : 6); steps++ )
		{
			var turned = TileGeometry.Turned( shape, steps );
			for ( var column = 1; column < CanvasColumns; column++ )
				for ( var row = 1; row < CanvasRows; row++ )
				{
					if ( ((column + row) & 1) != parity )
						continue;
					var cells = turned.Select( o => (C: column + o.C, R: row + o.R) ).ToArray();
					if ( cells.Any( c => c.C < 0 || c.R < 1 || c.C > CanvasColumns || c.R > CanvasRows || taken.Contains( c ) ) )
						continue;
					var edges = TileGeometry.SharedEdges( cells, taken );
					if ( taken.Count > 0 && edges == 0 )
						continue;
					var distance = Math.Pow( (cells.Average( c => c.C ) - centreC) * Column, 2 )
						+ Math.Pow( (cells.Average( c => c.R ) - centreR) * Row, 2 );
					if ( edges > best.Edges || edges == best.Edges && distance < best.Distance )
						best = (edges, distance, column, row, steps);
				}
		}
		if ( best.Edges < 0 )
			throw new CliException( $"No room left on the map for tile {tile.idNumber}{tile.tileSide}" );

		tile.position = new Vector2( (best.Column - shape[0].C) * Column, (best.Row - shape[0].R) * Row );
		tile.angle = best.Steps * 60;
	}

	/// <summary>
	/// Token positions are top-left corners in the token editor's 512x512 picture of the tile.
	/// Returns a spot on the hex farthest from the tokens already there.
	/// </summary>
	public static Vector2 TokenSpot( BaseTile tile, Token token )
	{
		if ( tile is SquareTile )
			return Enumerable.Range( 0, 9 ).Select( i => SquareSpace( i % 3 + 1, i / 3 + 1, token ) )
				.OrderByDescending( spot => tile.tokenList.Count == 0
					? -Math.Pow( spot.X - 230, 2 ) - Math.Pow( spot.Y - 230, 2 )
					: tile.tokenList.Min( t => Math.Pow( spot.X - t.position.X, 2 ) + Math.Pow( spot.Y - t.position.Y, 2 ) ) )
				.First();

		const double halfWidth = 32, tokenHalf = 25;
		var shape = Shape( tile );
		double minX = shape.Min( h => h.C ) * Column - halfWidth, maxX = shape.Max( h => h.C ) * Column + halfWidth;
		double minY = shape.Min( h => h.R ) * Row - Row, maxY = shape.Max( h => h.R ) * Row + Row;
		var scale = 512 / Math.Max( maxX - minX, maxY - minY );
		var spots = shape.Select( h => new Vector2(
			(h.C * Column - minX) * scale + (512 - (maxX - minX) * scale) / 2 - tokenHalf,
			(h.R * Row - minY) * scale + (512 - (maxY - minY) * scale) / 2 - tokenHalf ) );

		double Clearance( Vector2 spot ) => tile.tokenList.Count == 0
			? -Math.Pow( spot.X - 231, 2 ) - Math.Pow( spot.Y - 231, 2 )
			: tile.tokenList.Min( t => Math.Pow( spot.X - t.position.X, 2 ) + Math.Pow( spot.Y - t.position.Y, 2 ) );

		return spots.OrderByDescending( Clearance ).First();
	}
}
