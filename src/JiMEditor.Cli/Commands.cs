using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JiME;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

public static class Commands
{
	const string Usage = """
		yj - read and edit Your Journey scenarios (.jime)

		  yj guide                                     how adventures are put together
		  yj schema [Text|StatTest|block|objective|scenario|resolution]
		  yj catalog collections|monsters|tiles|terrain|items|titles
		  yj new    <file> --name "Title"
		  yj list   <file> events|triggers|objectives|blocks|tokens|threats|resolutions
		  yj get    <file> event|block|objective|resolution "Name"
		  yj get    <file> scenario
		  yj add    <file> event|block|objective --json <file or ->
		  yj add    <file> trigger "Name" [--multi]
		  yj add    <file> tile "Block" 208A
		  yj add    <file> token "Block" 208A "Event" [--triggered-by "Trigger"]
		  yj set    <file> event|block|objective|resolution "Name" field=value ...
		  yj set    <file> scenario field=value ...
		  yj remove <file> block|objective "Name"
		  yj remove <file> tile "Block" 208A
		  yj remove <file> token "Block" 208A "Event"
		  yj check  <file>

		Only Text and StatTest events can be added or changed. Saving keeps the old file as .bak.
		Close the scenario in the editor first: saving there would overwrite these changes.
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
		var command = args.Length == 0 ? "help" : args[0];

		if ( command is "help" or "-h" or "--help" )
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
				ScenarioFile.Save( scenario, path );
				output.WriteLine( "Created " + path );
				return 0;
			}
		}

		if ( command is not ("list" or "get" or "add" or "set" or "remove" or "check") )
			throw new CliException( $"Unknown command \"{command}\". Run yj help." );

		var file = Arg( 1, "file" );
		var s = ScenarioFile.Load( file );

		if ( command == "check" )
			return Check( s, output );

		if ( command == "list" )
		{
			List( s, Arg( 2, "what to list" ), output );
			return 0;
		}

		var kind = Arg( 2, "kind" );
		if ( command == "add" && kind == "trigger" )
		{
			var name = Arg( 3, "trigger name" );
			if ( !s.AddTrigger( name, args.Contains( "--multi" ) ) )
				throw new CliException( $"Trigger \"{name}\" already exists" );
			ScenarioFile.Save( s, file );
			output.WriteLine( $"Added trigger \"{name}\"" );
			return 0;
		}
		if ( kind != "event" )
			return ScenarioItems.Run( command, kind, args, s, file, input, output );
		if ( command == "remove" )
			throw new CliException( $"Cannot {command} \"{kind}\" yet" );

		if ( command == "get" )
		{
			output.WriteLine( Describe( Find( s, Arg( 3, "event name" ) ) ).ToString() );
			return 0;
		}

		if ( command == "add" )
		{
			var added = Add( s, ReadJson( args, input ) );
			ScenarioFile.Save( s, file );
			output.WriteLine( $"Added {added.interactionType} event \"{added.dataName}\"" );
			return 0;
		}

		// set
		var target = Editable( Find( s, Arg( 3, "event name" ) ) );
		var changes = new JObject();
		foreach ( var pair in args.Skip( 4 ) )
		{
			var split = pair.IndexOf( '=' );
			if ( split < 1 )
				throw new CliException( $"Expected field=value, got \"{pair}\"" );
			changes[pair[..split]] = pair[(split + 1)..];
		}
		if ( !changes.HasValues )
			throw new CliException( "Nothing to set" );
		if ( changes.ContainsKey( "dataName" ) )
			throw new CliException( "Renaming is not supported yet, because other items refer to events by name" );
		Apply( s, target, changes );
		ScenarioFile.Save( s, file );
		output.WriteLine( $"Updated \"{target.dataName}\"" );
		return 0;
	}

	/// <summary>Reads the object given by <c>--json &lt;file or -&gt;</c>.</summary>
	public static JObject ReadJson( string[] args, TextReader input )
	{
		if ( args.Length < 5 || args[3] != "--json" )
			throw new CliException( "Expected --json <file or ->" );
		try
		{
			return JObject.Parse( args[4] == "-" ? input.ReadToEnd() : File.ReadAllText( args[4] ) );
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

	static IInteraction Find( Scenario s, string name ) =>
		s.interactionObserver.FirstOrDefault( i => i.dataName == name && name != "None" )
		?? throw new CliException( $"No event named \"{name}\". Run: yj list <file> events" );

	static InteractionBase Editable( IInteraction interaction ) =>
		EventFields.Types.Values.Contains( interaction.GetType() )
			? (InteractionBase)interaction
			: throw new CliException( $"{interaction.interactionType} events cannot be changed by this tool yet" );

	static InteractionBase Add( Scenario s, JObject fields )
	{
		var typeName = (string?)fields["interactionType"];
		if ( typeName == null || !EventFields.Types.TryGetValue( typeName, out var type ) )
			throw new CliException( "interactionType must be one of: " + string.Join( ", ", EventFields.Types.Keys ) );
		var name = (string?)fields["dataName"];
		if ( string.IsNullOrWhiteSpace( name ) || name == "None" )
			throw new CliException( "dataName is required" );
		if ( s.interactionObserver.Any( i => i.dataName == name ) )
			throw new CliException( $"An event named \"{name}\" already exists" );

		var interaction = (InteractionBase)Activator.CreateInstance( type, name )!;
		var rest = (JObject)fields.DeepClone();
		rest.Remove( "interactionType" );
		Apply( s, interaction, rest );
		s.AddInteraction( (IInteraction)interaction );
		return interaction;
	}

	/// <summary>Every field is validated before the scenario is saved, so a bad one changes nothing.</summary>
	static void Apply( Scenario s, InteractionBase target, JObject changes )
	{
		var properties = EventFields.Of( target.GetType() ).ToDictionary( p => p.Name );
		foreach ( var change in changes.Properties() )
		{
			if ( !properties.TryGetValue( change.Name, out var property ) )
				throw new CliException( $"Unknown field \"{change.Name}\". Fields: {string.Join( ", ", properties.Keys )}" );
			EventFields.Write( target, property, change.Value );

			if ( EventFields.TriggerFields.Contains( change.Name ) )
				RequireTrigger( s, (string)property.GetValue( target )! );
		}

		if ( target is TextInteraction { hasActivated: true } and not { isTokenInteraction: true, isPersistent: true } )
			throw new CliException( "hasActivated needs a persistent token: set isTokenInteraction and isPersistent too" );
		if ( target.isTokenInteraction && target.triggerName != "None" )
			throw new CliException( "A token event is started by its token, so triggerName must be None" );
		if ( target.isTokenInteraction && target.tokenType is TokenType.None or TokenType.Start )
			throw new CliException( "A token event needs a tokenType other than None or Start" );
	}

	static JObject Describe( IInteraction interaction )
	{
		var result = new JObject
		{
			["dataName"] = interaction.dataName,
			["interactionType"] = interaction.interactionType.ToString(),
		};
		foreach ( var property in EventFields.Of( interaction.GetType() ) )
			if ( property.Name != "dataName" )
				result[property.Name] = EventFields.Read( interaction, property );
		return result;
	}

	static void Schema( string? typeName, TextWriter output )
	{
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
				output.WriteLine( "collections  (string)\n    " + EventFields.Descriptions["collections"] );
			return;
		}
		if ( typeName == null )
		{
			output.WriteLine( "Event types this tool can edit: " + string.Join( ", ", EventFields.Types.Keys ) );
			output.WriteLine( "Other kinds: " + string.Join( ", ", EventFields.Kinds.Keys ) );
			output.WriteLine( "Run: yj schema <type>" );
			return;
		}
		if ( !EventFields.Types.TryGetValue( typeName, out var type ) )
			throw new CliException( "No schema for \"" + typeName + "\" yet" );
		var defaults = Activator.CreateInstance( type, "name" )!;
		foreach ( var property in EventFields.Of( type ) )
		{
			var fallback = property.PropertyType == typeof( TextBookData )
				? "placeholder text"
				: EventFields.Read( defaults, property ).ToString( Formatting.None );
			output.WriteLine( $"{property.Name}  ({EventFields.TypeName( property.PropertyType )}; default {fallback})" );
			output.WriteLine( "    " + EventFields.Descriptions.GetValueOrDefault( property.Name, "" ) );
		}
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
			"blocks" => s.chapterObserver.Select( c =>
				$"{c.dataName}  [appears: {(c.dataName == "Start" ? "scenario start" : c.triggeredBy)}; {(c.isRandomTiles ? "random" : "fixed")}{(c.isDynamic ? ", dynamic" : "")}; "
				+ $"tiles: {string.Join( " ", c.tileObserver.OfType<BaseTile>().Select( t => t.idNumber + t.tileSide ) )}; random group: {c.randomInteractionGroup} x{c.randomInteractionGroupCount}]" ),
			"threats" => s.threatObserver.Select( t => $"{t.threshold} of {s.threatMax}: {t.triggerName}" ),
			"resolutions" => s.resolutionObserver.Where( r => !r.isEmpty ).Select( r =>
				$"{r.dataName}  [on: {r.triggerName}; {(s.scenarioEndStatus.GetValueOrDefault( r.dataName ) ? "success" : "failure")}]" ),
			_ => throw new CliException( $"Cannot list \"{what}\"" ),
		};
		foreach ( var line in lines )
			output.WriteLine( line );
	}

	static int Check( Scenario s, TextWriter output )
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
