using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using JiME;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

public static class Commands
{
	const string Usage =
		"""
		yj: build and query Your Journey (.jime) scenarios.

		  yj guide                                     how an adventure fits together (read first)
		  yj schema [type]                             fields of an event type, block, objective, ...
		  yj catalog collections|monsters|tiles|terrain|items|titles
		  yj new    <file> --name "Title" [--battle]   --battle: a battle map on tiles 998 and 999
		  yj check  <file>
		  yj apply  <file> <script or ->               run many steps; saves only if all succeed

		  yj list   <file> events|triggers|objectives|blocks|tiles|tokens|threats|resolutions|modifiers|attacks
		  yj refs   <file> event|trigger "Name"        what refers to it
		  yj get    <file> event|block|objective|resolution "Name"
		  yj get    <file> scenario
		  yj get    <file> tile "Block" 208A
		  yj add    <file> event|block|objective|resolution --json <file or ->  (or the JSON itself)
		  yj add    <file> trigger "Name" [--multi]
		  yj add    <file> tile "Block" 208A [x=.. y=.. angle=..]
		  yj add    <file> token "Block" 208A "Event" [--triggered-by "Trigger"] [--at x,y] [--angle degrees]
		                                             on a battle tile also [--space column,row], 1 to 3, to centre it on a space,
		                                             or [--edge column,row,left|right|top|bottom] for a wall or stream;
		                                             x,y is the top-left corner of the piece
		  yj add    <file> threat <threshold> "Event"
		  yj add    <file> modifier|attacks --json <file or ->     your own enemy bonus or attack group
		  yj get|set|rename|remove <file> modifier|attacks "Name" ...
		  yj set    <file> event|block|objective|resolution|trigger "Name" field=value ...
		  yj set    <file> scenario field=value ...
		  yj set    <file> tile "Block" 208A side=B x=.. y=.. angle=..   as list tiles shows them
		  yj set    <file> tile "Block" 208A flavorBookData="..."    text shown when the tile is explored
		  yj set    <file> tile "Block" 208A exploreTrigger="Name"   fired when the tile is explored
		  yj set    <file> scenario coverImage=picture.jpg
		  yj set    <file> token "Block" 208A "Event" x=.. y=.. angle=.. triggeredByName=..
		                                             "Event#2" is the second token for the same event
		  yj set    <file> threat <threshold> event=.. threshold=..
		  yj rename <file> event|trigger|block|objective|resolution "Old" "New"
		  yj remove <file> event|trigger|block|objective|resolution "Name" [--force]
		  yj remove <file> tile "Block" 208A
		  yj remove <file> token "Block" 208A "Event"
		  yj remove <file> threat <threshold>

		Translations (same files as the editor's translation export and import):
		  yj translation <file> list
		  yj translation <file> export <code> [out.json] [--missing]   "text" is what to fill in
		  yj translation <file> import <file.json>
		  yj translation <file> remove <code>

		Campaigns (a folder holding <id>.json and its scenarios; the game looks in Documents/Your Journey):
		  yj campaign new <folder> --name "Title"
		  yj campaign show|check|package <campaign.json>
		  yj campaign set     <campaign.json> field=value ...      coverImage=picture.png for its picture
		  yj campaign add     <campaign.json> <scenario.jime>      copies it in; edit the copy afterwards
		  yj campaign remove  <campaign.json> "file.jime"          moves it back out
		  yj campaign order   <campaign.json> "first.jime" "second.jime" ...
		  yj campaign trigger <campaign.json> add|remove "Name"    remembered from one scenario to the next

		A script for apply is a JSON list of steps, each like the commands above without the file:
		  [["add","trigger","door open"], ["add","event",{"dataName":"..."}]]
		Saving keeps the old file as .bak.
		""";

	public static int Run( string[] args, TextReader input, TextWriter output, TextWriter error )
	{
		try
		{
			return Dispatch( args, input, output );
		}
		catch ( CliException e )
		{
			error.WriteLine( "error: " + e.Message );
			return 2;
		}
	}

	static int Dispatch( string[] args, TextReader input, TextWriter output )
	{
		string Arg( int i, string what ) => i < args.Length ? args[i] : throw new CliException( $"Missing {what}. Run yj help." );

		var command = args.Length > 0 ? args[0] : "help";
		if ( command is "help" or "--help" or "-h" )
		{
			output.WriteLine( Usage );
			return 0;
		}
		if ( command == "guide" )
		{
			using var stream = typeof( Commands ).Assembly.GetManifestResourceStream( "AdventureGuide.md" )!;
			output.WriteLine( new StreamReader( stream ).ReadToEnd() );
			return 0;
		}

		Utils.Init();
		switch ( command )
		{
			case "campaign":
				return CampaignCommands.Run( args, output );
			case "schema":
				Schema( args.Length > 1 ? args[1] : null, output );
				return 0;
			case "catalog":
				Catalog( Arg( 1, "catalog name" ), output );
				return 0;
			case "new":
			{
				var path = Arg( 1, "file" );
				if ( File.Exists( path ) )
					throw new CliException( $"{path} already exists" );
				if ( Arg( 2, "--name" ) != "--name" )
					throw new CliException( "Expected --name \"Title\"" );
				var scenario = new Scenario { scenarioName = Arg( 3, "title" ) };
				if ( args.Contains( "--battle" ) )
					MakeBattleMap( scenario );
				ScenarioFile.Save( scenario, path );
				output.WriteLine( "Created " + path );
				return 0;
			}
		}

		if ( command is not ("list" or "refs" or "get" or "add" or "set" or "rename" or "remove" or "check" or "apply" or "translation") )
			throw new CliException( $"Unknown command \"{command}\". Run yj help." );

		var file = Arg( 1, "file" );
		var s = ScenarioFile.Load( file );

		if ( command == "check" )
			return Check( s, output );

		if ( command == "apply" )
		{
			var steps = ReadScript( Arg( 2, "script file or -" ), input );
			var changed = false;
			for ( var i = 0; i < steps.Count; i++ )
			{
				try
				{
					changed |= Execute( s, steps[i], input, output );
				}
				catch ( CliException e )
				{
					throw new CliException( $"Step {i + 1} ({string.Join( " ", steps[i].Take( 2 ) )}): {e.Message}. Nothing was saved." );
				}
			}
			if ( changed )
				ScenarioFile.Save( s, file );
			output.WriteLine( $"Applied {steps.Count} steps" );
			return 0;
		}

		if ( Execute( s, args.Where( ( _, i ) => i != 1 ).ToArray(), input, output ) )
			ScenarioFile.Save( s, file );
		return 0;
	}

	/// <summary>What the editor does when the scenario type is switched to Battle map.</summary>
	static void MakeBattleMap( Scenario s )
	{
		s.scenarioTypeJourney = false;
		s.chapterObserver[0].ToSquareTile();
		ScenarioItems.SyncTerrain( s );
		s.RefilterGlobalTilePool();
	}

	static List<string[]> ReadScript( string source, TextReader input )
	{
		try
		{
			var script = JArray.Parse( source == "-" ? input.ReadToEnd() : File.ReadAllText( source ) );
			return script.Select( step => step is JArray parts && parts.Count > 0
				? parts.Select( p => p.Type == JTokenType.String ? p.Value<string>()! : p.ToString( Formatting.None ) ).ToArray()
				: throw new CliException( "Each step is a list such as [\"add\",\"trigger\",\"name\"]" ) ).ToList();
		}
		catch ( Exception e ) when ( e is JsonException or IOException )
		{
			throw new CliException( "Could not read the script: " + e.Message );
		}
	}

	/// <summary>Runs one step against the loaded scenario. True if it changed something.</summary>
	static bool Execute( Scenario s, string[] op, TextReader input, TextWriter output )
	{
		string Arg( int i, string what ) => i < op.Length ? op[i] : throw new CliException( $"Missing {what}. Run yj help." );
		var command = op[0];

		if ( command == "check" )
		{
			Check( s, output );
			return false;
		}
		if ( command == "list" )
		{
			List( s, Arg( 1, "what to list" ), output );
			return false;
		}
		if ( command == "refs" )
		{
			var refKind = Arg( 1, "event or trigger" ) switch
			{
				"event" => RefKind.Event,
				"trigger" => RefKind.Trigger,
				_ => throw new CliException( "refs works on event or trigger" ),
			};
			var owners = References.To( s, refKind, Arg( 2, "name" ) );
			output.WriteLine( owners.Count == 0 ? "Nothing refers to it" : string.Join( Environment.NewLine, owners ) );
			return false;
		}

		if ( command == "translation" )
			return TranslationCommands.Run( op, s, output );

		var kind = Arg( 1, "kind" );
		return kind switch
		{
			"event" => EventCommands.Run( command, op, s, input, output ),
			"modifier" or "attacks" => CustomEnemies.Run( command, kind, op, s, input, output ),
			_ => ScenarioItems.Run( command, kind, op, s, input, output ),
		};
	}

	/// <summary>Reads the object after the kind: <c>--json &lt;file or -&gt;</c>, or the JSON itself.</summary>
	public static JObject ReadJson( string[] op, TextReader input )
	{
		try
		{
			if ( op.Length > 2 && op[2].TrimStart().StartsWith( '{' ) )
				return JObject.Parse( op[2] );
			if ( op.Length > 3 && op[2] == "--json" )
				return JObject.Parse( op[3] == "-" ? input.ReadToEnd() : File.ReadAllText( op[3] ) );
			throw new CliException( "Expected --json <file or ->" );
		}
		catch ( Exception e ) when ( e is JsonException or IOException )
		{
			throw new CliException( "Could not read the JSON: " + e.Message );
		}
	}

	public static void RequireTrigger( Scenario s, string trigger )
	{
		if ( trigger != "None" && !s.triggersObserver.Any( t => t.dataName == trigger ) )
			throw new CliException( $"No trigger named \"{trigger}\". Add it first: yj add <file> trigger \"{trigger}\"" );
	}

	/// <summary>field=value arguments as an object.</summary>
	public static JObject Pairs( IEnumerable<string> pairs )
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

	/// <summary>
	/// Runs an edit the way the editor's dialogs do, so that translations of changed or renamed text
	/// are re-keyed and marked for review.
	/// </summary>
	public static void Tracked( Scenario s, object item, Action edit )
	{
		if ( item is not Translatable t )
		{
			edit();
			return;
		}
		var values = t.CaptureStartingValues();
		var prefix = t.TranslationKeyPrefix();
		var keyName = t.TranslationKeyName();
		edit();
		t.ApplyTranslationUpdatesAfterEditorDialog( s.translationObserver, values, prefix, keyName );
	}

	static void Schema( string? typeName, TextWriter output )
	{
		if ( typeName == "modifier" )
		{
			output.WriteLine( "dataName, name (shown to players; defaults to dataName)" );
			output.WriteLine( $"Numbers added to the enemy (cost: points for random bonuses): {string.Join( ", ", CustomEnemies.ModifierNumbers )}" );
			output.WriteLine( $"true/false: {string.Join( ", ", CustomEnemies.ModifierFlags )}" );
			output.WriteLine( "applicableTo  (enemy names; limits random bonuses, empty means any)" );
			output.WriteLine( "Use on an enemy group: \"modifiers\":[\"name\"]" );
			return;
		}
		if ( typeName == "attacks" )
		{
			output.WriteLine( "dataName" );
			output.WriteLine( "attacks  (list; the app picks one at random)" );
			output.WriteLine( "    text: shown when the enemy attacks. effect: optional after effect." );
			output.WriteLine( "    damage, fear: three numbers, for 1, 2 and 3 enemies left in the group." );
			output.WriteLine( "    negate: one of " + string.Join( ", ", Enum.GetNames<Ability>() ) );
			output.WriteLine( "Use on an enemy group: \"attacks\":\"dataName\"" );
			return;
		}
		if ( typeName != null && EventFields.Kinds.ContainsKey( typeName ) )
		{
			foreach ( var property in EventFields.Of( typeName ) )
			{
				output.WriteLine( $"{property.Name}  ({EventFields.TypeName( property.PropertyType )})" );
				output.WriteLine( "    " + EventFields.Describe( typeName.ToLowerInvariant(), property.Name ) );
			}
			if ( typeName == "block" )
				output.WriteLine( "tiles  (list such as [\"208A\",\"301A\"]; only when adding)" );
			if ( typeName == "scenario" )
			{
				output.WriteLine( "collections  (string)\n    " + EventFields.Descriptions["collections"] );
				output.WriteLine( "coverImage  (path to a .png or .jpg, or none)\n    Picture shown for the scenario. Large ones are shrunk to fit 2560x1440." );
			}
			return;
		}
		if ( typeName == null )
		{
			output.WriteLine( "Event types this tool can edit: " + string.Join( ", ", EventFields.Types.Keys ) );
			output.WriteLine( "Other kinds: " + string.Join( ", ", EventFields.Kinds.Keys ) + ", modifier, attacks" );
			output.WriteLine( "Run: yj schema <type>" );
			return;
		}
		if ( !EventFields.Types.TryGetValue( typeName, out var type ) )
			throw new CliException( "No schema for \"" + typeName + "\"" );
		var defaults = Activator.CreateInstance( type, "name" )!;
		foreach ( var property in EventFields.Of( type ) )
		{
			var fallback = property.PropertyType == typeof( TextBookData )
				? "placeholder text"
				: EventFields.Read( defaults, property ).ToString( Formatting.None );
			output.WriteLine( $"{property.Name}  ({EventFields.TypeName( property.PropertyType )}; default {fallback})" );
			output.WriteLine( "    " + EventFields.Descriptions.GetValueOrDefault( property.Name, "" ) );
		}
		foreach ( var field in ListFields.Of( type ) )
			output.WriteLine( $"{field.Name}  (list)\n    {EventFields.Descriptions[field.Name]}" );
		if ( type == typeof( ThreatInteraction ) )
			output.WriteLine( "    Group settings: enemy, name, count (1-3), easy, normal, hard, ranged, modifiers, attacks, " + string.Join( ", ", ListFields.GroupNumbers.Keys ) );
	}

	static void List( Scenario s, string what, TextWriter output )
	{
		IEnumerable<string> lines = what switch
		{
			"tokens" => s.chapterObserver.SelectMany( c => c.tileObserver.OfType<BaseTile>().SelectMany( tile => tile.tokenList.Select( t =>
				$"{c.dataName} / {tile.idNumber}{tile.tileSide}: {t.tokenType} -> {t.triggerName}" + (t.triggeredByName == "None" ? "" : $"  [appears on: {t.triggeredByName}]") ) ) ),
			"events" => s.interactionObserver.Where( i => i.dataName != "None" ).Select( i =>
				$"{i.interactionType,-11} {i.dataName}  [{(i.isTokenInteraction ? "token " + i.tokenType : "trigger " + i.triggerName)}]" ),
			"triggers" => s.triggersObserver.Where( t => !t.isEmpty ).Select( t => t.dataName + (t.isMultiTrigger ? "  [multi]" : "") ),
			"objectives" => s.objectiveObserver.Where( o => !o.isEmpty ).Select( o =>
				$"{o.dataName}  [starts: {(o.dataName == s.objectiveName ? "scenario start" : o.triggeredByName)}; completes: {o.triggerName}; then: {o.nextTrigger}]" ),
			"tiles" => s.chapterObserver.SelectMany( c => c.tileObserver.OfType<BaseTile>().Select( t => $"{c.dataName} / {t.idNumber}{t.tileSide}: "
				+ (c.isRandomTiles ? "arranged by the app" : string.Create( CultureInfo.InvariantCulture, $"x={Math.Round( t.position.X, 4 )} y={Math.Round( t.position.Y, 4 )} angle={t.angle}" )) ) ),
			"blocks" => s.chapterObserver.Select( c =>
				$"{c.dataName}  [appears: {(c.dataName == "Start" ? "scenario start" : c.triggeredBy)}; {(c.isRandomTiles ? "random" : "fixed")}{(c.isDynamic ? ", dynamic" : "")}; "
				+ $"tiles: {string.Join( " ", c.tileObserver.OfType<BaseTile>().Select( t => t.idNumber + t.tileSide ) )}; random group: {c.randomInteractionGroup} x{c.randomInteractionGroupCount}]" ),
			"threats" => s.threatObserver.Select( t => $"{t.threshold} of {s.threatMax}: {t.triggerName}" ),
			"resolutions" => s.resolutionObserver.Where( r => !r.isEmpty ).Select( r =>
				$"{r.dataName}  [on: {r.triggerName}; {(s.scenarioEndStatus.GetValueOrDefault( r.dataName ) ? "success" : "failure")}]" ),
			"attacks" => s.activationsObserver.Select( a =>
				$"{a.dataName}  [{a.activations.Count} attacks{(a.id >= MonsterActivations.START_OF_CUSTOM_ACTIVATIONS ? ", custom" : "")}]" ),
			"modifiers" => s.monsterModifierObserver.Select( m => $"{m.name}  [health {m.health}, armor {m.armor}, sorcery {m.sorcery}, damage {m.damage}, fear {m.fear}]" ),
			_ => throw new CliException( $"Cannot list \"{what}\"" ),
		};
		foreach ( var line in lines )
			output.WriteLine( line );
	}

	public static int Check( Scenario s, TextWriter output )
	{
		var checker = new ErrorChecker();
		checker.CheckErrors( s );
		var flow = FlowCheck.Run( s );
		output.WriteLine( "Editor checks: " + checker.Errors );
		output.WriteLine( "Flow checks: " + (flow.Count == 0 ? "None Found" : "\n" + string.Join( "\n", flow )) );
		return checker.WarningItems.Count + flow.Count == 0 ? 0 : 1;
	}

	static void Catalog( string name, TextWriter output )
	{
		var collections = Collection.Values.Where( c => c.ID != Collection.NONE.ID && c.ID != Collection.CUSTOM.ID );
		IEnumerable<string> lines = name switch
		{
			"collections" => collections.Select( c => $"{c.ID} {c.Name}: {c.Monsters.Length} monsters, {c.TileNumbers.Length} tile numbers" ),
			"monsters" => collections.SelectMany( c => c.Monsters.Select( m => $"{m.id,2} {(MonsterType)m.id,-22} {c.Name}" ) ),
			"tiles" => collections.SelectMany( c => c.TileNumbers.Select( n => $"{n}  token spaces {n / 100 % 10}  {c.Name}" ) ),
			"terrain" => Enum.GetValues<TerrainType>().Where( t => t != TerrainType.None ).Select( t => $"{t,-10} {Collection.FromTerrainType( t ).Name}" ),
			"items" => Items.list.Where( i => i.id != 0 ).Select( i => $"{i.id,3} {i.dataName}  [{i.slot}, tier {i.tier}, {Collection.FromID( i.collection ).Name}]" ),
			"titles" => Titles.list.Where( t => t.id != 0 ).Select( t => $"{t.id,3} {t.dataName}  [{Collection.FromID( t.collection ).Name}]" ),
			_ => throw new CliException( $"No catalog named \"{name}\"" ),
		};
		foreach ( var line in lines )
			output.WriteLine( line );
	}
}
