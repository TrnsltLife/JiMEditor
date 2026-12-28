using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using JiME;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

/// <summary>Tile blocks, tiles, tokens, objectives, resolutions and scenario settings.</summary>
static class ScenarioItems
{
	const int MaxTilesPerBlock = 5; // the editor's limit

	public static bool Run( string command, string kind, string[] op, Scenario s, TextReader input, TextWriter output )
	{
		string Arg( int i, string what ) => i < op.Length ? op[i] : throw new CliException( $"Missing {what}. Run yj help." );
		var force = op.Contains( "--force" );
		string done;

		switch ( command, kind )
		{
			case ("get", "block" or "objective" or "resolution"):
				var shown = Find( s, kind, Arg( 2, "name" ) );
				var described = Describe( kind, shown );
				if ( shown is TextBookData ending )
					described["success"] = s.scenarioEndStatus.GetValueOrDefault( ending.dataName );
				output.WriteLine( described.ToString() );
				return false;
			case ("get", "tile"):
				var holder = Block( s, Arg( 2, "block" ) );
				output.WriteLine( TileJson( holder, Tile( holder, Arg( 3, "tile" ) ) ).ToString() );
				return false;
			case ("get", "scenario"):
				var settings = Describe( kind, s );
				settings["coverImage"] = CoverImage.Describe( s.coverImage );
				settings["collections"] = string.Join( ", ", s.collectionObserver.Select( c => c.Name ) );
				output.WriteLine( settings.ToString() );
				return false;

			case ("add", "trigger"):
				var trigger = Arg( 2, "trigger name" );
				if ( op.Contains( "--campaign" ) )
					throw new CliException( "Campaign triggers belong to the campaign: yj campaign trigger <campaign.json> add \"Name\"" );
				if ( trigger == "None" || !s.AddTrigger( trigger, op.Contains( "--multi" ) ) )
					throw new CliException( $"Trigger \"{trigger}\" already exists" );
				done = $"Added trigger \"{trigger}\"";
				break;
			case ("add", "block"):
				done = $"Added tile block \"{AddBlock( s, Commands.ReadJson( op, input ) ).dataName}\"";
				break;
			case ("add", "objective"):
				done = $"Added objective \"{AddObjective( s, Commands.ReadJson( op, input ) ).dataName}\"";
				break;
			case ("add", "resolution"):
				done = $"Added ending \"{AddResolution( s, Commands.ReadJson( op, input ) ).dataName}\"";
				break;
			case ("add", "tile"):
				done = AddTile( s, Block( s, Arg( 2, "block" ) ), Arg( 3, "tile such as 208A" ), op.Length > 4 ? Commands.Pairs( op.Skip( 4 ) ) : null );
				break;
			case ("add", "token"):
				string? Option( string name ) => Array.IndexOf( op, name ) is var at && at < 0 ? null : Arg( at + 1, name );
				var host2 = Block( s, Arg( 2, "block" ) );
				done = AddToken( s, host2, Arg( 3, "tile" ), Arg( 4, "event name" ), Option( "--triggered-by" ) ?? "None" );
				var placing = new JObject();
				if ( Option( "--space" ) is { } space )
					placing["space"] = space;
				if ( Option( "--edge" ) is { } edge )
					placing["edge"] = edge;
				if ( Option( "--at" )?.Split( ',' ) is { } xy )
				{
					if ( xy.Length != 2 )
						throw new CliException( "--at is x,y" );
					placing["x"] = xy[0];
					placing["y"] = xy[1];
				}
				if ( Option( "--angle" ) is { } angle )
					placing["angle"] = angle;
				var target = Tile( host2, Arg( 3, "tile" ) );
				if ( placing.HasValues )
					PlaceToken( s, target, target.tokenList.Last(), placing );
				break;
			case ("add", "threat"):
				var threshold = Threshold( s, Arg( 2, "threshold" ) );
				var threat = new Threat( ThreatName( s ), threshold ) { triggerName = ThreatEvent( s, Arg( 3, "event name" ) ) };
				s.threatObserver.Add( threat );
				SortThreats( s );
				done = $"Added threat threshold {threshold}";
				break;

			case ("set", "block" or "objective" or "resolution"):
				var item = Find( s, kind, Arg( 2, "name" ) );
				var changes = Commands.Pairs( op.Skip( 3 ) );
				if ( item is TextBookData resolution && changes["success"] is { } success )
				{
					s.scenarioEndStatus[resolution.dataName] = Flag( "success", success.ToString() );
					changes.Remove( "success" );
				}
				Commands.Tracked( s, item, () => Apply( s, kind, item, changes ) );
				done = "Updated";
				break;
			case ("set", "scenario"):
				var values = Commands.Pairs( op.Skip( 2 ) );
				Commands.Tracked( s, s, () => Apply( s, kind, s, values ) );
				done = "Updated scenario";
				break;
			case ("set", "trigger"):
				var flags = Trigger( s, Arg( 2, "name" ) );
				foreach ( var (key, value) in Commands.Pairs( op.Skip( 3 ) ) )
					switch ( key )
					{
						case "multi": flags.isMultiTrigger = Flag( key, value!.ToString() ); break;
						default: throw new CliException( "A trigger has multi; use yj rename for its name" );
					}
				done = "Updated trigger";
				break;
			case ("set", "tile"):
				done = SetTile( s, Block( s, Arg( 2, "block" ) ), Arg( 3, "tile" ), Commands.Pairs( op.Skip( 4 ) ) );
				break;
			case ("set", "token"):
				var on = Tile( Block( s, Arg( 2, "block" ) ), Arg( 3, "tile" ) );
				PlaceToken( s, on, Token( on, Arg( 4, "event name" ) ), Commands.Pairs( op.Skip( 5 ) ) );
				done = "Updated token";
				break;
			case ("set", "threat"):
				var changing = Threat( s, Arg( 2, "threshold" ) );
				foreach ( var (key, value) in Commands.Pairs( op.Skip( 3 ) ) )
					switch ( key )
					{
						case "event": changing.triggerName = ThreatEvent( s, value!.ToString() ); break;
						case "threshold": changing.threshold = Threshold( s, value!.ToString() ); break;
						default: throw new CliException( "A threat has event and threshold" );
					}
				SortThreats( s );
				done = "Updated threat";
				break;

			case ("rename", _):
				done = Rename( s, kind, Arg( 2, "old name" ), Arg( 3, "new name" ) );
				break;

			case ("remove", "trigger"):
				var gone = Trigger( s, Arg( 2, "name" ) );
				var users = References.To( s, RefKind.Trigger, gone.dataName );
				if ( users.Count > 0 && !force )
					throw new CliException( $"\"{gone.dataName}\" is used by {string.Join( ", ", users )}. Add --force to remove it and those links" );
				References.Replace( s, RefKind.Trigger, gone.dataName, null );
				s.triggersObserver.Remove( gone );
				done = "Removed trigger";
				break;
			case ("remove", "block"):
				var block = Block( s, Arg( 2, "block" ) );
				if ( block.dataName == "Start" )
					throw new CliException( "The Start block cannot be removed" );
				foreach ( var t in block.tileObserver.OfType<BaseTile>() )
					s.globalTilePool.Add( t.idNumber );
				s.RemoveChapter( block );
				done = "Removed tile block";
				break;
			case ("remove", "objective"):
				var objective = (Objective)Find( s, kind, Arg( 2, "name" ) );
				s.objectiveObserver.Remove( objective );
				if ( s.objectiveName == objective.dataName )
					s.objectiveName = "None";
				done = "Removed objective";
				break;
			case ("remove", "resolution"):
				var removed = (TextBookData)Find( s, kind, Arg( 2, "name" ) );
				if ( s.lastStandFailedResolution == removed.dataName )
					throw new CliException( "This is the Last Stand Failed ending. Pick another first: yj set <file> scenario lastStandFailedResolution=..." );
				s.resolutionObserver.Remove( removed );
				s.scenarioEndStatus.Remove( removed.dataName );
				done = "Removed ending";
				break;
			case ("remove", "tile"):
				var from = Block( s, Arg( 2, "block" ) );
				var tile = Tile( from, Arg( 3, "tile" ) );
				from.RemoveTile( tile );
				s.globalTilePool.Add( tile.idNumber );
				done = $"Removed tile {tile.idNumber}{tile.tileSide} and its tokens";
				break;
			case ("remove", "token"):
				var host = Tile( Block( s, Arg( 2, "block" ) ), Arg( 3, "tile" ) );
				var token = Token( host, Arg( 4, "event name" ) );
				host.tokenList.Remove( token );
				if ( token.tokenType == TokenType.Start )
					host.isStartTile = false;
				done = "Removed token";
				break;
			case ("remove", "threat"):
				s.threatObserver.Remove( Threat( s, Arg( 2, "threshold" ) ) );
				done = "Removed threat threshold";
				break;

			default:
				throw new CliException( $"Cannot {command} \"{kind}\"" );
		}

		output.WriteLine( done );
		return true;
	}

	static bool Flag( string name, string value ) =>
		bool.TryParse( value, out var flag ) ? flag : throw new CliException( $"{name} must be true or false" );

	static Trigger Trigger( Scenario s, string name ) =>
		s.triggersObserver.FirstOrDefault( t => !t.isEmpty && t.dataName == name && name != "None" ) is not { } found
			? throw new CliException( $"No trigger named \"{name}\"" )
			: found.isCampaignTrigger ? throw new CliException( $"\"{name}\" is a campaign trigger; use yj campaign trigger" )
			: found;

	/// <summary>The token for an event; "Event#2" is the second one for the same event.</summary>
	static Token Token( BaseTile tile, string eventName )
	{
		var match = Regex.Match( eventName, "^(.*)#([0-9]+)$" );
		var (name, nth) = match.Success && !tile.tokenList.Any( t => t.triggerName == eventName )
			? (match.Groups[1].Value, int.Parse( match.Groups[2].Value ))
			: (eventName, 1);
		return tile.tokenList.Where( t => t.triggerName == name ).ElementAtOrDefault( nth - 1 )
			?? throw new CliException( $"No token for \"{eventName}\" on that tile" );
	}

	static void PlaceToken( Scenario s, BaseTile tile, Token token, JObject changes )
	{
		var x = token.position.X;
		var y = token.position.Y;
		// Battle map tokens such as walls sit on the edges, partly outside the picture.
		var (low, high) = tile is SquareTile ? (-60, 470) : (0, 462);
		double Number( string name, string text, double min, double max ) =>
			double.TryParse( text, System.Globalization.CultureInfo.InvariantCulture, out var n ) && n >= min && n <= max
				? n : throw new CliException( $"{name} must be {min} to {max}" );
		foreach ( var (key, value) in changes )
		{
			var text = value!.ToString();
			switch ( key )
			{
				case "x": x = Number( key, text, low, high ); break;
				case "y": y = Number( key, text, low, high ); break;
				case "angle": token.angle = Number( key, text, 0, 359 ); break;
				case "space":
					if ( tile is not SquareTile || Regex.Match( text, "^([1-3]),([1-3])$" ) is not { Success: true } cell )
						throw new CliException( "space is column,row (each 1 to 3) on a battle tile" );
					var spot = TileLayout.SquareSpace( int.Parse( cell.Groups[1].Value ), int.Parse( cell.Groups[2].Value ), token );
					(x, y) = (spot.X, spot.Y);
					break;
				case "edge":
					if ( tile is not SquareTile || Regex.Match( text, "^([1-3]),([1-3]),(left|right|top|bottom)$" ) is not { Success: true } line )
						throw new CliException( "edge is column,row,side on a battle tile; side is left, right, top or bottom" );
					var (place, turn) = TileLayout.SquareEdge( int.Parse( line.Groups[1].Value ), int.Parse( line.Groups[2].Value ), line.Groups[3].Value, token );
					(x, y, token.angle) = (place.X, place.Y, turn);
					break;
				case "triggeredByName":
					Commands.RequireTrigger( s, text );
					token.triggeredByName = text;
					break;
				default: throw new CliException( "A token has x, y, angle, space, edge and triggeredByName" );
			}
		}
		token.position = new Vector2( x, y );
	}

	static int Threshold( Scenario s, string text )
	{
		if ( !int.TryParse( text, out var value ) || value < 1 || value > s.threatMax )
			throw new CliException( $"A threshold is 1 to threatMax ({s.threatMax})" );
		if ( s.threatObserver.Any( t => t.threshold == value ) )
			throw new CliException( $"There is already a threshold at {value}" );
		return value;
	}

	static Threat Threat( Scenario s, string threshold ) =>
		s.threatObserver.FirstOrDefault( t => t.threshold.ToString() == threshold )
		?? throw new CliException( $"No threshold at {threshold}. Run: yj list <file> threats" );

	static string ThreatName( Scenario s )
	{
		var name = "Threat";
		for ( var i = 2; s.threatObserver.Any( t => t.dataName == name ); i++ )
			name = $"Threat {i}";
		return name;
	}

	static string ThreatEvent( Scenario s, string name )
	{
		var found = s.interactionObserver.FirstOrDefault( i => i.dataName == name && name != "None" )
			?? throw new CliException( $"No event named \"{name}\". A threshold runs an event" );
		if ( found.isTokenInteraction || found is StartInteraction )
			throw new CliException( "A threshold cannot run a token event" );
		return name;
	}

	/// <summary>The app takes thresholds in the order saved.</summary>
	static void SortThreats( Scenario s )
	{
		var sorted = s.threatObserver.OrderBy( t => t.threshold ).ToList();
		for ( var i = 0; i < sorted.Count; i++ )
			s.threatObserver[i] = sorted[i];
	}

	static string Rename( Scenario s, string kind, string oldName, string newName )
	{
		if ( string.IsNullOrWhiteSpace( newName ) || newName == "None" )
			throw new CliException( "A name is required, and cannot be None" );
		bool taken = kind switch
		{
			"trigger" => s.triggersObserver.Any( t => t.dataName == newName ),
			"block" => s.chapterObserver.Any( c => c.dataName == newName ),
			"objective" => s.objectiveObserver.Any( o => o.dataName == newName ),
			"resolution" => s.resolutionObserver.Any( r => r.dataName == newName ),
			_ => throw new CliException( $"Cannot rename a {kind}" ),
		};
		if ( taken )
			throw new CliException( $"A {kind} named \"{newName}\" already exists" );

		if ( kind == "trigger" )
		{
			var trigger = Trigger( s, oldName );
			Commands.Tracked( s, trigger, () => trigger.dataName = newName );
			References.Replace( s, RefKind.Trigger, oldName, newName );
		}
		else
		{
			var item = Find( s, kind, oldName );
			if ( item is Chapter { dataName: "Start" } || item is Chapter && newName is "Start" or "Random" )
				throw new CliException( "Start and Random are reserved block names" );
			Commands.Tracked( s, item, () =>
			{
				switch ( item )
				{
					case Chapter c: c.dataName = newName; break;
					case Objective o: o.dataName = newName; break;
					case TextBookData r: r.dataName = newName; break;
				}
			} );
			if ( kind == "objective" && s.objectiveName == oldName )
				s.objectiveName = newName;
			if ( kind == "resolution" )
			{
				if ( s.scenarioEndStatus.Remove( oldName, out var success ) )
					s.scenarioEndStatus[newName] = success;
				if ( s.lastStandFailedResolution == oldName )
					s.lastStandFailedResolution = newName;
			}
		}
		return $"Renamed \"{oldName}\" to \"{newName}\"";
	}

	static TextBookData AddResolution( Scenario s, JObject fields )
	{
		var name = (string?)fields["dataName"];
		if ( string.IsNullOrWhiteSpace( name ) || name == "None" )
			throw new CliException( "dataName is required" );
		var success = Flag( "success", fields["success"]?.ToString() ?? "(missing)" );
		var resolution = new TextBookData( name ) { pages = [""] };
		var rest = (JObject)fields.DeepClone();
		rest.Remove( "dataName" );
		rest.Remove( "success" );
		Apply( s, "resolution", resolution, rest );
		if ( !s.AddResolution( resolution, success ) )
			throw new CliException( $"An ending named \"{name}\" already exists" );
		return resolution;
	}

	static object Find( Scenario s, string kind, string name ) => kind switch
	{
		"block" => Block( s, name ),
		"objective" => s.objectiveObserver.FirstOrDefault( o => !o.isEmpty && o.dataName == name )
			?? throw new CliException( $"No objective named \"{name}\"" ),
		_ => s.resolutionObserver.FirstOrDefault( r => !r.isEmpty && r.dataName == name )
			?? throw new CliException( $"No resolution named \"{name}\"" ),
	};

	static Chapter Block( Scenario s, string name ) =>
		s.chapterObserver.FirstOrDefault( c => c.dataName == name )
		?? throw new CliException( $"No tile block named \"{name}\". Run: yj list <file> blocks" );

	static (int Number, string Side) ParseTile( string text )
	{
		var match = Regex.Match( text.ToUpperInvariant(), "^([0-9]{3})([AB])$" );
		return match.Success
			? (int.Parse( match.Groups[1].Value ), match.Groups[2].Value)
			: throw new CliException( $"Tiles are written like 208A, not \"{text}\"" );
	}

	static BaseTile Tile( Chapter block, string text )
	{
		var (number, side) = ParseTile( text );
		return block.tileObserver.OfType<BaseTile>().FirstOrDefault( t => t.idNumber == number && t.tileSide == side )
			?? throw new CliException( $"Tile block \"{block.dataName}\" has no tile {number}{side}" );
	}

	static string AddTile( Scenario s, Chapter block, string text, JObject? at = null )
	{
		var (number, side) = ParseTile( text );
		var square = number is 998 or 999;
		if ( square == s.scenarioTypeJourney )
			throw new CliException( square ? "Tiles 998 and 999 are for battle maps (yj new <file> --name .. --battle)"
				: "A battle map uses only tiles 998 and 999" );
		if ( square && block.isRandomTiles )
			throw new CliException( "A battle map block cannot have random tiles" );
		if ( block.tileObserver.Count >= MaxTilesPerBlock )
			throw new CliException( $"A tile block holds at most {MaxTilesPerBlock} tiles" );
		var collection = Collection.FromTileNumber( number );
		if ( !s.collectionObserver.Contains( collection ) )
			throw new CliException( $"Tile {number} needs a collection this scenario does not use. See: yj catalog tiles" );
		if ( !s.globalTilePool.Contains( number ) )
			throw new CliException( $"Tile {number} is unknown or already on the map" );

		var tile = BaseTile.CreateTile( number );
		tile.tileSide = side;
		tile.useGraphic = s.useTileGraphics;
		tile.ChangeColor( block.tileObserver.Count );
		at = (JObject?)at?.DeepClone();
		if ( at != null )
			SetTileContent( s, tile, at );
		if ( at is { HasValues: true } )
			PutTile( s.chapterObserver.SelectMany( c => c.tileObserver.OfType<BaseTile>() ), block, tile, at );
		else if ( square )
			TileLayout.PlaceSquare( tile, s.chapterObserver.SelectMany( c => c.tileObserver.OfType<BaseTile>() ).ToList() );
		else if ( block.isRandomTiles )
			TileLayout.SetRoot( tile ); // the app arranges random blocks itself
		else
			TileLayout.Place( tile, block.tileObserver.OfType<BaseTile>().ToList() );
		block.AddTile( tile );
		s.globalTilePool.Remove( number );
		return $"Added tile {number}{side} to \"{block.dataName}\" ({tile.tokenCount} token spaces)";
	}

	/// <summary>
	/// Takes what happens on exploring a tile out of <paramref name="changes"/> and applies it: the editor's
	/// "Exploration Text" and "Fire This Trigger When Explored".
	/// </summary>
	static void SetTileContent( Scenario s, BaseTile tile, JObject changes )
	{
		if ( changes["flavorBookData"] is { } text )
		{
			if ( tile is not HexTile hex )
				throw new CliException( "A battle map tile has no exploration text" );
			Commands.Tracked( s, hex, () => hex.flavorBookData.pages[0] = text.ToString() );
			changes.Remove( "flavorBookData" );
		}
		if ( changes["exploreTrigger"] is { } value )
		{
			var trigger = value.ToString() is { Length: > 0 } name ? name : "None";
			if ( tile is not HexTile && trigger != "None" )
				throw new CliException( "A battle map is never explored, so its tiles cannot fire a trigger" );
			Commands.RequireTrigger( s, trigger );
			tile.triggerName = trigger;
			changes.Remove( "exploreTrigger" );
		}
	}

	static string SetTile( Scenario s, Chapter block, string text, JObject changes )
	{
		if ( changes.Count == 0 )
			throw new CliException( "A tile has side, x, y, angle, flavorBookData and exploreTrigger" );
		var tile = Tile( block, text );
		var at = (JObject)changes.DeepClone();
		SetTileContent( s, tile, at );
		if ( !at.HasValues )
			return $"Updated tile {tile.idNumber}{tile.tileSide}";
		var side = at["side"]?.ToString().ToUpperInvariant() ?? tile.tileSide;
		if ( side is not ("A" or "B") )
			throw new CliException( "A tile has side=A or side=B" );
		at.Remove( "side" );
		var flip = side != tile.tileSide;
		tile.tileSide = side;

		// The two sides have different shapes, so a flipped hex tile and its tokens are placed again.
		if ( at.HasValues )
			PutTile( block.tileObserver.OfType<BaseTile>(), block, tile, at );
		else if ( flip && tile is not SquareTile && !block.isRandomTiles )
			TileLayout.Place( tile, block.tileObserver.OfType<BaseTile>().Where( t => t != tile ).ToList() );

		if ( flip && tile is not SquareTile )
		{
			TileLayout.SetRoot( tile );
			var tokens = tile.tokenList.ToList();
			tile.tokenList.Clear();
			foreach ( var token in tokens )
			{
				token.position = TileLayout.TokenSpot( tile, token );
				tile.tokenList.Add( token );
			}
			return $"Tile {tile.idNumber} now shows side {side}; its tokens were placed again. Run yj check";
		}
		return flip ? $"Tile {tile.idNumber} now shows side {side}"
			: at.HasValues ? $"Moved tile {tile.idNumber}{side}. Run yj check"
			: $"Tile {tile.idNumber} already shows side {side}";
	}

	/// <summary>Puts a tile where the caller says: the x, y and angle that <c>yj list &lt;file&gt; tiles</c> shows.</summary>
	static void PutTile( IEnumerable<BaseTile> others, Chapter block, BaseTile tile, JObject at )
	{
		if ( block.isRandomTiles )
			throw new CliException( "The app arranges a random block itself, so its tiles have no position" );
		double Number( string key, double otherwise )
		{
			if ( at[key] is not { } value )
				return otherwise;
			return double.TryParse( value.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n )
				? n : throw new CliException( $"{key} must be a number" );
		}
		if ( at.Properties().FirstOrDefault( p => p.Name is not ("x" or "y" or "angle") ) is { } unknown )
			throw new CliException( $"Unknown tile field \"{unknown.Name}\". A tile has side, x, y, angle, flavorBookData and exploreTrigger" );
		var placed = others.Contains( tile );
		if ( !placed && (at["x"] == null || at["y"] == null) )
			throw new CliException( "Give both x and y" );
		var (x, y, angle) = (Number( "x", placed ? 0 : double.NaN ), Number( "y", 0 ), Number( "angle", placed ? tile.angle : 0 ));
		if ( tile.position is { } current )
			(x, y) = (at["x"] == null ? current.X : x, at["y"] == null ? current.Y : y);

		if ( tile is SquareTile )
		{
			if ( angle != 0 || !TileLayout.IsSquarePlace( x, y ) || others.Any( t => t != tile && t.position.X == x && t.position.Y == y ) )
				throw new CliException( "A battle map tile goes at x=75 y=150 or x=475 y=150, one tile in each, without an angle" );
			(tile.position, tile.angle) = (new Vector2( x, y ), 0);
			return;
		}

		var (column, row) = (Math.Round( x / TileGeometry.Column ), Math.Round( y / TileGeometry.Row ));
		if ( Math.Abs( x - column * TileGeometry.Column ) > 0.5 || Math.Abs( y - row * TileGeometry.Row ) > 0.5 )
			throw new CliException( $"Tiles sit on a hex grid: x is a multiple of {TileGeometry.Column}, y of {TileGeometry.Row.ToString( System.Globalization.CultureInfo.InvariantCulture )}" );
		if ( angle % 60 != 0 || Math.Abs( angle ) >= 360 )
			throw new CliException( "angle is a multiple of 60, from -300 to 300" );
		TileLayout.SetRoot( tile );
		(tile.position, tile.angle) = (new Vector2( column * TileGeometry.Column, row * TileGeometry.Row ), angle);
	}

	static string AddToken( Scenario s, Chapter block, string tileText, string eventName, string triggeredBy )
	{
		var tile = Tile( block, tileText );
		var target = s.interactionObserver.FirstOrDefault( i => i.dataName == eventName )
			?? throw new CliException( $"No event named \"{eventName}\"" );
		var isStart = target is StartInteraction;
		if ( !isStart && !target.isTokenInteraction )
			throw new CliException( $"\"{eventName}\" is not a token event. Set isTokenInteraction=true on it first" );
		if ( eventName.Contains( "GRP" ) )
			throw new CliException( "Events in a random group are placed by the app; set randomInteractionGroup on the block" );
		if ( tile.tokenList.Count >= tile.tokenCount && !s.ignoreTokenLimits )
			throw new CliException( $"Tile {tileText} has no free token space (limit {tile.tokenCount})" );
		if ( isStart && block.dataName != "Start" )
			throw new CliException( "The Starting Position goes in the Start block" );
		if ( isStart && s.chapterObserver.SelectMany( c => c.tileObserver.OfType<BaseTile>() ).Any( t => t.isStartTile ) )
			throw new CliException( "The map already has a Starting Position" );
		Commands.RequireTrigger( s, triggeredBy );

		var token = new Token( TokenType.Search ) { triggeredByName = triggeredBy };
		token.ApplyInteraction( target );
		token.position = TileLayout.TokenSpot( tile, token ); // needs the token's kind for its size
		tile.tokenList.Add( token );
		if ( isStart )
			tile.isStartTile = true;
		return $"Added {token.tokenType} token for \"{eventName}\" on {tileText}";
	}

	static Chapter AddBlock( Scenario s, JObject fields )
	{
		var name = (string?)fields["dataName"];
		if ( string.IsNullOrWhiteSpace( name ) || name is "None" or "Random" or "Start" )
			throw new CliException( "dataName is required, and cannot be None, Random or Start" );
		if ( s.chapterObserver.Any( c => c.dataName == name ) )
			throw new CliException( $"A tile block named \"{name}\" already exists" );
		// Each is "208A", or an object as yj get <file> block shows it, to repeat a layout.
		var tiles = (fields["tiles"] as JArray)?.ToList() ?? [];
		if ( tiles.Count == 0 )
			throw new CliException( "A tile block needs \"tiles\", such as [\"208A\"]" );

		var block = new Chapter( name );
		var rest = (JObject)fields.DeepClone();
		rest.Remove( "tiles" );
		rest.Remove( "dataName" );
		block.exploredAllTilesTrigger = "None";
		if ( !rest.ContainsKey( "flavorBookData" ) )
			rest["flavorBookData"] = ""; // otherwise the editor's placeholder text would show in the game
		Apply( s, "block", block, rest );
		if ( block.triggeredBy == "None" )
			throw new CliException( "triggeredBy is required: it is what makes the block appear" );
		s.AddChapter( block );
		foreach ( var entry in tiles )
		{
			if ( entry is not JObject tile )
			{
				AddTile( s, block, entry.ToString() );
				continue;
			}
			var at = (JObject)tile.DeepClone();
			foreach ( var extra in new[] { "tile", "tokenSpaces", "tokens" } )
				at.Remove( extra ); // tokens are added with yj add token
			AddTile( s, block, tile["tile"]?.ToString() ?? throw new CliException( "A tile entry needs \"tile\"" ), at );
		}
		return block;
	}

	static Objective AddObjective( Scenario s, JObject fields )
	{
		var name = (string?)fields["dataName"];
		if ( string.IsNullOrWhiteSpace( name ) || name == "None" )
			throw new CliException( "dataName is required" );
		if ( s.objectiveObserver.Any( o => o.dataName == name ) )
			throw new CliException( $"An objective named \"{name}\" already exists" );

		var objective = new Objective( name );
		var rest = (JObject)fields.DeepClone();
		rest.Remove( "dataName" );
		Apply( s, "objective", objective, rest );
		s.AddObjective( objective );
		return objective;
	}

	static void Apply( Scenario s, string kind, object target, JObject changes )
	{
		var properties = EventFields.Of( kind ).ToDictionary( p => p.Name );
		foreach ( var change in changes.Properties() )
		{
			if ( kind == "scenario" && change.Name == "collections" )
			{
				SetCollections( s, change.Value.ToString() );
				continue;
			}
			if ( kind == "scenario" && change.Name == "coverImage" )
			{
				s.coverImage = CoverImage.Read( change.Value.ToString() );
				continue;
			}
			if ( !properties.TryGetValue( change.Name, out var property ) )
				throw new CliException( $"Unknown field \"{change.Name}\". Fields: {string.Join( ", ", properties.Keys )}" );
			if ( change.Name == "dataName" )
				throw new CliException( "Use yj rename to change a name" );
			EventFields.Write( target, property, change.Value );
			if ( change.Name is "initialScout" or "subsequentScout" && (int)property.GetValue( target )! > 4 )
				throw new CliException( $"{change.Name} is 0 to 4" );
			if ( EventFields.TriggerFields.Contains( change.Name ) )
				Commands.RequireTrigger( s, (string)property.GetValue( target )! );
		}

		if ( target is Chapter block )
		{
			if ( changes.ContainsKey( "flavorBookData" ) )
				block.noFlavorText = block.flavorBookData.pages[0] == "";
			if ( block.isPreExplored && block.dataName != "Start" && changes.ContainsKey( "isPreExplored" ) )
				throw new CliException( "Only the Start block can begin explored" );
			block.usesRandomGroups = block.randomInteractionGroup != "None";
			if ( block.usesRandomGroups && block.randomInteractionGroupCount == 0 )
				throw new CliException( "Set randomInteractionGroupCount along with randomInteractionGroup" );
			if ( !block.usesRandomGroups )
				block.randomInteractionGroupCount = 0;
		}
		if ( kind == "scenario" && s.objectiveName != "None" && !s.objectiveObserver.Any( o => o.dataName == s.objectiveName ) )
			throw new CliException( $"No objective named \"{s.objectiveName}\"" );
		if ( kind == "scenario" && changes.ContainsKey( "lastStandFailedResolution" )
			&& !s.resolutionObserver.Any( r => r.dataName == s.lastStandFailedResolution ) )
			throw new CliException( $"No ending named \"{s.lastStandFailedResolution}\"" );
	}

	static void SetCollections( Scenario s, string list )
	{
		var wanted = list.Split( ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
			.Select( name => name.Equals( "Villains of Eriador", StringComparison.OrdinalIgnoreCase ) ? Collection.FromID( 2 ) // misspelt in the model
				: Collection.Values.Append( Collection.CUSTOM ).FirstOrDefault( c => c.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) )
				?? throw new CliException( $"No collection named \"{name}\". See: yj catalog collections" ) )
			.Append( Collection.CORE_SET ).Distinct().ToList();
		s.collectionObserver.Clear();
		foreach ( var collection in wanted )
			s.collectionObserver.Add( collection );
		if ( !s.scenarioTypeJourney )
			SyncTerrain( s );
	}

	/// <summary>
	/// Keeps the built-in terrain events of a battle map to the collections in use. The editor adds
	/// all of them, which its own error check then reports for collections that are off.
	/// </summary>
	public static void SyncTerrain( Scenario s )
	{
		var placed = s.chapterObserver.SelectMany( c => c.tileObserver.OfType<BaseTile>() ).SelectMany( t => t.tokenList )
			.Select( t => t.triggerName ).ToHashSet();
		foreach ( var terrain in Utils.defaultTerrainInteractions )
		{
			var present = s.interactionObserver.FirstOrDefault( i => i.dataName == terrain.dataName );
			var collection = Collection.FromTerrainType( ((InteractionBase)terrain).terrainType );
			var enabled = collection == Collection.NONE || s.collectionObserver.Contains( collection );
			if ( enabled && present == null )
				s.interactionObserver.Add( terrain );
			else if ( !enabled && present != null && !placed.Contains( present.dataName ) )
				s.interactionObserver.Remove( present );
		}
	}

	static JObject TileJson( Chapter block, BaseTile t )
	{
		var tile = new JObject { ["tile"] = t.idNumber + t.tileSide };
		if ( !block.isRandomTiles )
		{
			tile["x"] = Math.Round( t.position.X, 4 );
			tile["y"] = Math.Round( t.position.Y, 4 );
			tile["angle"] = t.angle;
		}
		if ( t is HexTile hex )
			tile["flavorBookData"] = hex.flavorBookData.pages[0];
		tile["exploreTrigger"] = t.triggerName;
		tile["tokenSpaces"] = t.tokenCount;
		tile["tokens"] = new JArray( t.tokenList.Select( k => new JObject
		{
			["type"] = k.tokenType.ToString(),
			["event"] = k.triggerName,
			["triggeredBy"] = k.triggeredByName,
		} ) );
		return tile;
	}

	static JObject Describe( string kind, object target )
	{
		var result = new JObject();
		foreach ( var property in EventFields.Of( kind ) )
			result[property.Name] = EventFields.Read( target, property );
		if ( target is Chapter block )
			result["tiles"] = new JArray( block.tileObserver.OfType<BaseTile>().Select( t => TileJson( block, t ) ) );
		if ( target is TextBookData resolution )
			result.AddFirst( new JProperty( "dataName", resolution.dataName ) );
		return result;
	}
}
