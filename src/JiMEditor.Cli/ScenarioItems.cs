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

	public static int Run( string command, string kind, string[] args, Scenario s, string file, TextReader input, TextWriter output )
	{
		string Arg( int i, string what ) => i < args.Length ? args[i] : throw new CliException( $"Missing {what}. Run yj help." );
		string done;

		switch ( command, kind )
		{
			case ("get", "block" or "objective" or "resolution"):
				output.WriteLine( Describe( kind, Find( s, kind, Arg( 3, "name" ) ) ).ToString() );
				return 0;
			case ("get", "scenario"):
				var settings = Describe( kind, s );
				settings["collections"] = string.Join( ", ", s.collectionObserver.Select( c => c.Name ) );
				output.WriteLine( settings.ToString() );
				return 0;

			case ("add", "block"):
				done = $"Added tile block \"{AddBlock( s, Commands.ReadJson( args, input ) ).dataName}\"";
				break;
			case ("add", "objective"):
				done = $"Added objective \"{AddObjective( s, Commands.ReadJson( args, input ) ).dataName}\"";
				break;
			case ("add", "tile"):
				done = AddTile( s, Block( s, Arg( 3, "block" ) ), Arg( 4, "tile such as 208A" ) );
				break;
			case ("add", "token"):
				var option = Array.IndexOf( args, "--triggered-by" );
				done = AddToken( s, Block( s, Arg( 3, "block" ) ), Arg( 4, "tile" ), Arg( 5, "event name" ),
					option < 0 ? "None" : Arg( option + 1, "trigger" ) );
				break;

			case ("set", "block" or "objective" or "resolution"):
				var item = Find( s, kind, Arg( 3, "name" ) );
				Apply( s, kind, item, Pairs( args.Skip( 4 ) ) );
				done = "Updated";
				break;
			case ("set", "scenario"):
				Apply( s, kind, s, Pairs( args.Skip( 3 ) ) );
				done = "Updated scenario";
				break;

			case ("remove", "block"):
				var block = Block( s, Arg( 3, "block" ) );
				if ( block.dataName == "Start" )
					throw new CliException( "The Start block cannot be removed" );
				foreach ( var t in block.tileObserver.OfType<BaseTile>() )
					s.globalTilePool.Add( t.idNumber );
				s.RemoveChapter( block );
				done = "Removed tile block";
				break;
			case ("remove", "objective"):
				var objective = (Objective)Find( s, kind, Arg( 3, "name" ) );
				s.objectiveObserver.Remove( objective );
				if ( s.objectiveName == objective.dataName )
					s.objectiveName = "None";
				done = "Removed objective";
				break;
			case ("remove", "tile"):
				var from = Block( s, Arg( 3, "block" ) );
				var tile = Tile( from, Arg( 4, "tile" ) );
				from.RemoveTile( tile );
				s.globalTilePool.Add( tile.idNumber );
				done = $"Removed tile {tile.idNumber}{tile.tileSide} and its tokens";
				break;
			case ("remove", "token"):
				var host = Tile( Block( s, Arg( 3, "block" ) ), Arg( 4, "tile" ) );
				var token = host.tokenList.FirstOrDefault( t => t.triggerName == Arg( 5, "event name" ) )
					?? throw new CliException( "No such token on that tile" );
				host.tokenList.Remove( token );
				if ( token.tokenType == TokenType.Start )
					host.isStartTile = false;
				done = "Removed token";
				break;

			default:
				throw new CliException( $"Cannot {command} \"{kind}\" yet" );
		}

		ScenarioFile.Save( s, file );
		output.WriteLine( done );
		return 0;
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

	static string AddTile( Scenario s, Chapter block, string text )
	{
		var (number, side) = ParseTile( text );
		if ( number is 998 or 999 )
			throw new CliException( "Battle map tiles are not supported yet" );
		if ( block.tileObserver.Count >= MaxTilesPerBlock )
			throw new CliException( $"A tile block holds at most {MaxTilesPerBlock} tiles" );
		var collection = Collection.FromTileNumber( number );
		if ( !s.collectionObserver.Contains( collection ) )
			throw new CliException( $"Tile {number} needs a collection this scenario does not use. See: yj catalog tiles" );
		if ( !s.globalTilePool.Contains( number ) )
			throw new CliException( $"Tile {number} is unknown or already on the map" );

		var tile = new HexTile( number ) { tileSide = side, useGraphic = s.useTileGraphics };
		tile.ChangeColor( block.tileObserver.Count );
		if ( block.isRandomTiles )
			TileLayout.SetRoot( tile ); // the app arranges random blocks itself
		else
			TileLayout.Place( tile, block.tileObserver.OfType<BaseTile>().ToList() );
		block.AddTile( tile );
		s.globalTilePool.Remove( number );
		return $"Added tile {number}{side} to \"{block.dataName}\" ({tile.tokenCount} token spaces)";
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

		var token = new Token( TokenType.Search ) { position = TileLayout.TokenSpot( tile ), triggeredByName = triggeredBy };
		token.ApplyInteraction( target );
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
		var tiles = (fields["tiles"] as JArray)?.Select( t => (string)t! ).ToList() ?? [];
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
		foreach ( var tile in tiles )
			AddTile( s, block, tile );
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

	static JObject Pairs( IEnumerable<string> pairs )
	{
		var changes = new JObject();
		foreach ( var pair in pairs )
		{
			var split = pair.IndexOf( '=' );
			if ( split < 1 )
				throw new CliException( $"Expected field=value, got \"{pair}\"" );
			changes[pair[..split]] = pair[(split + 1)..];
		}
		return changes.HasValues ? changes : throw new CliException( "Nothing to set" );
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
			if ( !properties.TryGetValue( change.Name, out var property ) )
				throw new CliException( $"Unknown field \"{change.Name}\". Fields: {string.Join( ", ", properties.Keys )}" );
			if ( change.Name == "dataName" && property.GetValue( target ) is string current && current != (string?)change.Value
				&& !(target is Chapter or Objective && (string?)change.Value is null) )
				throw new CliException( "Renaming is not supported yet" );
			EventFields.Write( target, property, change.Value );
			if ( EventFields.TriggerFields.Contains( change.Name ) )
				Commands.RequireTrigger( s, (string)property.GetValue( target )! );
		}

		if ( target is Chapter block )
		{
			if ( changes.ContainsKey( "flavorBookData" ) )
				block.noFlavorText = block.flavorBookData.pages[0] == "";
			block.usesRandomGroups = block.randomInteractionGroup != "None";
			if ( block.usesRandomGroups && block.randomInteractionGroupCount == 0 )
				throw new CliException( "Set randomInteractionGroupCount along with randomInteractionGroup" );
			if ( !block.usesRandomGroups )
				block.randomInteractionGroupCount = 0;
		}
		if ( kind == "scenario" && s.objectiveName != "None" && !s.objectiveObserver.Any( o => o.dataName == s.objectiveName ) )
			throw new CliException( $"No objective named \"{s.objectiveName}\"" );
	}

	static void SetCollections( Scenario s, string list )
	{
		var wanted = list.Split( ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
			.Select( name => Collection.Values.FirstOrDefault( c => c.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) )
				?? throw new CliException( $"No collection named \"{name}\". See: yj catalog collections" ) )
			.Append( Collection.CORE_SET ).Distinct().ToList();
		s.collectionObserver.Clear();
		foreach ( var collection in wanted )
			s.collectionObserver.Add( collection );
	}

	static JObject Describe( string kind, object target )
	{
		var result = new JObject();
		foreach ( var property in EventFields.Of( kind ) )
			result[property.Name] = EventFields.Read( target, property );
		if ( target is Chapter block )
			result["tiles"] = new JArray( block.tileObserver.OfType<BaseTile>().Select( t => new JObject
			{
				["tile"] = t.idNumber + t.tileSide,
				["tokenSpaces"] = t.tokenCount,
				["tokens"] = new JArray( t.tokenList.Select( k => new JObject
				{
					["type"] = k.tokenType.ToString(),
					["event"] = k.triggerName,
					["triggeredBy"] = k.triggeredByName,
				} ) ),
			} ) );
		if ( target is TextBookData resolution )
			result.AddFirst( new JProperty( "dataName", resolution.dataName ) );
		return result;
	}
}
