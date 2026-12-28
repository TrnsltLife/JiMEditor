using System;
using System.IO;
using System.Linq;
using JiME;
using JiMEditor.Cli;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JiMEditor.Avalonia.Tests;

public class CliTests
{
	static (int Code, string Out, string Error) Run( string input, params string[] args )
	{
		var output = new StringWriter();
		var error = new StringWriter();
		var code = Commands.Run( args, new StringReader( input ), output, error );
		return (code, output.ToString(), error.ToString());
	}

	static void WithScenario( Action<string> test ) => ModelTestEnvironment.RunInSta( () =>
	{
		var folder = Directory.CreateTempSubdirectory( "yj-test-" );
		try
		{
			var file = Path.Combine( folder.FullName, "story.jime" );
			Assert.Equal( 0, Run( "", "new", file, "--name", "Test" ).Code );
			test( file );
		}
		finally
		{
			folder.Delete( recursive: true );
		}
	} );

	[Fact]
	public void EveryEditableFieldHasADescription()
	{
		var missing = EventFields.Types.Values.SelectMany( EventFields.Of ).Select( p => p.Name ).Distinct()
			.Where( n => !EventFields.Descriptions.ContainsKey( n ) ).ToList();

		Assert.Empty( missing );
		foreach ( var kind in EventFields.Kinds.Keys )
			Assert.All( EventFields.Of( kind ), p => Assert.NotEqual( "", EventFields.Describe( kind, p.Name ) ) );
	}

	[Fact]
	public void ScenarioBuiltFromNothing_PassesEveryCheck() => WithScenario( file =>
	{
		void Ok( string input, params string[] args )
		{
			var result = Run( input, args );
			Assert.True( result.Code == 0, string.Join( " ", args ) + ": " + result.Error + result.Out );
		}

		Ok( "", "set", file, "scenario", "introBookData=A ranger is missing.", "objectiveName=Default Objective" );
		Ok( "", "set", file, "objective", "Default Objective", "objectiveReminder=Find the ranger",
			"textBookData=Search the road." );
		Ok( "", "add", file, "trigger", "ranger found" );
		Ok( "", "set", file, "objective", "Default Objective", "triggerName=ranger found", "nextTrigger=Scenario Succeeded" );
		Ok( "", "set", file, "resolution", "Default Success Resolution", "pages=Found." );
		Ok( "", "set", file, "resolution", "Default Failure Resolution", "pages=Lost." );
		Ok( "", "set", file, "resolution", "Default Last Stand Failed Resolution", "pages=Fallen." );
		Ok( """{"dataName":"Camp","interactionType":"Text","isTokenInteraction":true,"textBookData":"A camp.","eventBookData":"Tracks."}""",
			"add", file, "event", "--json", "-" );
		Ok( "", "add", file, "tile", "Start", "200A" );
		Ok( "", "add", file, "tile", "Start", "300A" );
		Ok( "", "add", file, "tile", "Start", "305B" );
		Ok( "", "add", file, "token", "Start", "200A", "Starting Position" );
		Ok( "", "add", file, "token", "Start", "300A", "Camp" );
		Ok( """{"dataName":"Dark","interactionType":"Text","isTokenInteraction":true,"tokenType":"Darkness","isPersistent":true,"hasActivated":true,"persistentText":"Darkness","textBookData":"Darkness","eventBookData":"Darkness"}""",
			"add", file, "event", "--json", "-" );
		Assert.Contains( "\"Dark\" is not on any token", Run( "", "check", file ).Out );
		Ok( "", "add", file, "token", "Start", "305B", "Dark" );
		Assert.Equal( 2, Run( "", "set", file, "event", "Camp", "hasActivated=true" ).Code ); // not persistent
		Ok( "", "add", file, "trigger", "gate open" );
		Ok( """{"dataName":"Hill","triggeredBy":"gate open","tiles":["208A","101A"]}""", "add", file, "block", "--json", "-" );

		Ok( "", "check", file );
		Assert.Equal( 2, Run( "", "add", file, "tile", "Hill", "200B" ).Code ); // 200 is already on the map
	} );

	[Fact]
	public void EveryCoreTileShape_CanBeLaidOutWithoutOverlap() => ModelTestEnvironment.RunInSta( () =>
	{
		ModelTestEnvironment.EnsureUtilsInitialized();
		Utils.LoadHexData();
		foreach ( var side in new[] { "A", "B" } )
			foreach ( var group in Collection.CORE_SET.TileNumbers.Where( n => n < 900 ).Chunk( 5 ) )
			{
				var placed = new System.Collections.Generic.List<BaseTile>();
				foreach ( var number in group )
				{
					var tile = new HexTile( number ) { tileSide = side };
					TileLayout.Place( tile, placed );
					var others = placed.SelectMany( TileGeometry.Cells ).ToHashSet();
					Assert.DoesNotContain( TileGeometry.Cells( tile ), others.Contains );
					Assert.True( placed.Count == 0 || TileGeometry.SharedEdges( TileGeometry.Cells( tile ), others ) > 0 );
					placed.Add( tile );
				}
			}
	} );

	[Fact]
	public void AddedEvent_CanBeReadBackAndChanged() => WithScenario( file =>
	{
		Assert.Equal( 0, Run( "", "add", file, "trigger", "tracks found" ).Code );
		var add = Run( """
			{"dataName":"Broken camp","interactionType":"StatTest","isTokenInteraction":true,"testAttribute":"Wisdom",
			 "successValue":2,"successTrigger":"tracks found","passBookData":"Tracks lead north."}
			""", "add", file, "event", "--json", "-" );
		Assert.True( add.Code == 0, add.Error );
		Assert.Equal( 0, Run( "", "set", file, "event", "Broken camp", "successValue=3" ).Code );

		var read = JObject.Parse( Run( "", "get", file, "event", "Broken camp" ).Out );

		Assert.Equal( "Wisdom", (string?)read["testAttribute"] );
		Assert.Equal( 3, (int?)read["successValue"] );
		Assert.Equal( "Tracks lead north.", (string?)read["passBookData"] );
		Assert.True( File.Exists( file + ".bak" ) );
	} );

	[Theory]
	[InlineData( "succesValue=2" )]
	[InlineData( "testAttribute=Luck" )]
	[InlineData( "testAttribute=99" )]
	[InlineData( "successValue=lots" )]
	[InlineData( "successTrigger=never added" )]
	public void BadChange_IsRejected_AndLeavesTheFileUntouched( string change ) => WithScenario( file =>
	{
		Run( """{"dataName":"Camp","interactionType":"StatTest"}""", "add", file, "event", "--json", "-" );
		var before = File.ReadAllText( file );

		var result = Run( "", "set", file, "event", "Camp", "loreReward=5", change );

		Assert.Equal( 2, result.Code );
		Assert.Equal( before, File.ReadAllText( file ) );
	} );

	[Fact]
	public void FlowCheck_ReportsTriggerSharedByDifferentKindsOfListener() => WithScenario( file =>
	{
		var scenario = ScenarioFile.Load( file );
		scenario.AddTrigger( "shared" );
		scenario.AddChapter( new Chapter( "Cave" ) { triggeredBy = "shared" } );
		scenario.AddInteraction( new TextInteraction( "Echo" ) { triggerName = "shared" } );

		Assert.Contains( FlowCheck.Run( scenario ), w => w.Contains( "\"shared\"" ) );
	} );

	[Fact]
	public void FlowCheck_WarnsWhenTheReplacedTokenCanBeUsedUp() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","event",{"dataName":"Old","interactionType":"Text","isTokenInteraction":true}],
			["add","event",{"dataName":"New","interactionType":"Text","isTokenInteraction":true}],
			["add","event",{"dataName":"Swap","interactionType":"Replace","eventToReplace":"Old","replaceWithEvent":"New"}]]
			""" );
		Assert.Contains( FlowCheck.Run( ScenarioFile.Load( file ) ), w => w.Contains( "\"Swap\"" ) );

		MustRun( file, "[['set','event','Old','isPersistent=true']]" );
		Assert.DoesNotContain( FlowCheck.Run( ScenarioFile.Load( file ) ), w => w.Contains( "\"Swap\"" ) );
	} );

	[Fact]
	public void CustomBonusAndAttacks_SurviveSaveAndReload() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","modifier",{"dataName":"Barrow Chill","fear":1,"immuneStun":true}],
			["add","attacks",{"dataName":"Claws","attacks":[{"text":"It claws at you.","damage":[1,2,3],"fear":[0,1,1],"negate":"agility"}]}],
			["add","event",{"dataName":"Ambush","interactionType":"Threat","groups":[{"enemy":"OrcHunter","modifiers":["Barrow Chill"],"attacks":"Claws"}]}]]
			""" );
		var ambush = Run( "", "get", file, "event", "Ambush" ).Out;
		Assert.Contains( "Barrow Chill", ambush );
		Assert.Contains( "Claws", ambush );
		Assert.Contains( "It claws at you.", Run( "", "get", file, "attacks", "Claws" ).Out );

		Assert.Equal( 2, Run( "", "remove", file, "modifier", "Barrow Chill" ).Code );
		Assert.Equal( 2, Run( "", "remove", file, "modifier", "Armored" ).Code );
		Assert.Equal( 0, Run( "", "remove", file, "modifier", "Barrow Chill", "--force" ).Code );
		Assert.Equal( 0, Run( "", "remove", file, "attacks", "Claws", "--force" ).Code );
		Assert.DoesNotContain( "Claws", Run( "", "get", file, "event", "Ambush" ).Out );
	} );

	[Fact]
	public void BattleMap_TakesSquareTilesAndTerrain() => WithScenario( file =>
	{
		File.Delete( file );
		Assert.Equal( 0, Run( "", "new", file, "--name", "Skirmish", "--battle" ).Code );
		MustRun( file, """
			[["add","tile","Start","998A"],["add","tile","Start","999B"],
			["add","token","Start","998A","Starting Position","--space","1,3"],
			["add","token","Start","999B","Terrain: Wall","--at","-0.5,230","--angle","90"],
			["add","token","Start","999B","Terrain: Wall","--space","2,2"],
			["set","token","Start","999B","Terrain: Wall#2","x=100"]]
			""" );
		var scenario = ScenarioFile.Load( file );
		var tiles = scenario.chapterObserver[0].tileObserver.OfType<BaseTile>().ToList();
		Assert.False( scenario.scenarioTypeJourney );
		Assert.Equal( 475, tiles[1].position.X );
		Assert.Equal( 100, tiles[1].tokenList[1].position.X );
		Assert.Equal( 90, tiles[1].tokenList[0].angle );

		// The right side of the middle space: a third of 512 across, and centred on it.
		MustRun( file, "[['set','token','Start','999B','Terrain: Wall','edge=2,2,right']]" );
		var wall = ScenarioFile.Load( file ).chapterObserver[0].tileObserver.OfType<BaseTile>().Last().tokenList[0];
		var (width, height) = TileLayout.SquareTokenSize( wall.tokenType, wall.terrainType );
		Assert.Equal( 512 * 2 / 3d, wall.position.X + width / 2, 0.1 );
		Assert.Equal( 256, wall.position.Y + height / 2, 0.1 );
		Assert.Equal( 0, wall.angle );
		Assert.Empty( FlowCheck.Run( scenario ) );
		var checker = new ErrorChecker();
		checker.CheckErrors( scenario );
		Assert.DoesNotContain( "Terrain:", checker.Errors );
		Assert.Equal( 2, Run( "", "add", file, "tile", "Start", "200A" ).Code );
	} );

	[Fact]
	public void Campaign_KeepsItsTriggersOutOfTheScenarios() => WithScenario( file =>
	{
		var folder = Path.GetDirectoryName( file )!;
		var created = Run( "", "campaign", "new", Path.Combine( folder, "campaigns" ), "--name", "Long Road" );
		Assert.True( created.Code == 0, created.Error );
		var campaign = created.Out.Trim()["Created ".Length..];

		Assert.Equal( 0, Run( "", "campaign", "add", campaign, file ).Code );
		Assert.Equal( 0, Run( "", "campaign", "trigger", campaign, "add", "saved the elf" ).Code );
		var copy = Path.Combine( Path.GetDirectoryName( campaign )!, "story.jime" );
		MustRun( copy, """
			[["add","event",{"dataName":"Thanks","interactionType":"Text","triggerName":"saved the elf [CMPN]"}]]
			""" );
		Assert.DoesNotContain( "isCampaignTrigger\": true", File.ReadAllText( copy ) );
		Assert.Contains( "saved the elf [CMPN]", Run( "", "list", copy, "triggers" ).Out );
		Assert.Equal( 2, Run( "", "campaign", "trigger", campaign, "remove", "saved the elf" ).Code );
		Assert.Equal( 2, Run( "", "add", copy, "trigger", "x", "--campaign" ).Code );

		Assert.Equal( 0, Run( "", "campaign", "package", campaign ).Code );
		Assert.Single( Directory.GetFiles( Path.GetDirectoryName( campaign )!, "*.zip" ) );
	} );

	[Fact]
	public void Translation_ExportsFillsInAndImports() => WithScenario( file =>
	{
		var table = Path.Combine( Path.GetDirectoryName( file )!, "de.json" );
		MustRun( file, """
			[["add","event",{"dataName":"Well","interactionType":"Text","eventBookData":"An old well."}]]
			""" );
		Assert.Equal( 0, Run( "", "translation", file, "export", "de", table ).Code );
		var exported = JObject.Parse( File.ReadAllText( table ) );
		var row = exported["translationItems"]!.First( i => (string?)i["original"] == "An old well." );
		row["text"] = "Ein alter Brunnen.";
		File.WriteAllText( table, exported.ToString() );

		var imported = Run( "", "translation", file, "import", table );
		Assert.True( imported.Code == 0, imported.Error );
		Assert.Contains( "de (German)", Run( "", "translation", file, "list" ).Out );
		Assert.DoesNotContain( "An old well.", Run( "", "translation", file, "export", "de", "--missing" ).Out );

		MustRun( file, "[['set','event','Well','eventBookData=A deep well.']]" );
		Assert.Contains( "Ein alter Brunnen.", Run( "", "translation", file, "export", "de", "--missing" ).Out );
	} );

	[Fact]
	public void CoverImage_IsStoredAndShrunk() => WithScenario( file =>
	{
		var picture = Path.Combine( Path.GetDirectoryName( file )!, "art.png" );
		using ( var bitmap = new SkiaSharp.SKBitmap( 4000, 1000 ) )
		using ( var data = bitmap.Encode( SkiaSharp.SKEncodedImageFormat.Png, 90 ) )
			File.WriteAllBytes( picture, data.ToArray() );

		var set = Run( "", "set", file, "scenario", "coverImage=" + picture );
		Assert.True( set.Code == 0, set.Error );
		Assert.Contains( "2560x640 image", Run( "", "get", file, "scenario" ).Out );
		Assert.Equal( 0, Run( "", "set", file, "scenario", "coverImage=none" ).Code );
		Assert.Null( ScenarioFile.Load( file ).coverImage );
		Assert.Equal( 2, Run( "", "set", file, "scenario", "coverImage=art.gif" ).Code );
	} );

	[Fact]
	public void FlippedTile_KeepsItsTokens() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","tile","Start","200A"],["add","tile","Start","300A"],
			["add","token","Start","300A","Starting Position"],["set","tile","Start","300A","side=B"]]
			""" );
		var scenario = ScenarioFile.Load( file );
		var tile = scenario.chapterObserver[0].tileObserver.OfType<BaseTile>().Last();
		Assert.Equal( "B", tile.tileSide );
		Assert.Single( tile.tokenList );
		var checker = new ErrorChecker();
		checker.CheckErrors( scenario );
		Assert.DoesNotContain( "overlaps", checker.Errors );
		Assert.DoesNotContain( "not connected", checker.Errors );
	} );

	[Fact]
	public void TileLayout_CanBeReadAndGivenBack() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","tile","Start","200A"],["add","tile","Start","300A"],["set","tile","Start","300A","angle=-60"]]
			""" );
		var shown = Run( "", "list", file, "tiles" ).Out;
		var block = JObject.Parse( Run( "", "get", file, "block", "Start" ).Out );

		var copy = file + ".copy.jime";
		Assert.Equal( 0, Run( "", "new", copy, "--name", "Next" ).Code );
		foreach ( var tile in block["tiles"]! )
		{
			var added = Run( "", "add", copy, "tile", "Start", (string)tile["tile"]!, $"x={tile["x"]}", $"y={tile["y"]}", $"angle={tile["angle"]}" );
			Assert.True( added.Code == 0, added.Error );
		}
		Assert.Equal( shown, Run( "", "list", copy, "tiles" ).Out );

		var inBlock = new JObject { ["dataName"] = "Later", ["triggeredBy"] = "go", ["tiles"] = block["tiles"]!.DeepClone() };
		foreach ( var tile in inBlock["tiles"]! )
			tile["tile"] = (string)tile["tile"]! == "200A" ? "201A" : "301A";
		MustRun( file, $"[['add','trigger','go'],['add','block',{inBlock.ToString( Newtonsoft.Json.Formatting.None )}]]" );
		Assert.Contains( "Later / 301A: " + shown.Split( "300A: " )[1].Trim(), Run( "", "list", file, "tiles" ).Out );

		Assert.NotEqual( 0, Run( "", "set", file, "tile", "Start", "300A", "angle=45" ).Code );
		Assert.NotEqual( 0, Run( "", "set", file, "tile", "Start", "300A", "x=10" ).Code );
	} );

	[Fact]
	public void TileExplorationText_CanBeSetChangedReadAndCleared() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","tile","Start","200A"],["set","tile","Start","200A","flavorBookData=Mud."],
			["add","trigger","go"],["add","block",{"dataName":"Later","triggeredBy":"go","tiles":[{"tile":"301A","flavorBookData":"Ash."}]}]]
			""" );
		string Text( string block, string tile ) => (string)JObject.Parse( Run( "", "get", file, "tile", block, tile ).Out )["flavorBookData"]!;
		Assert.Equal( "Mud.", Text( "Start", "200A" ) );
		Assert.Equal( "Ash.", Text( "Later", "301A" ) );

		Assert.Equal( 0, Run( "", "set", file, "tile", "Start", "200A", "flavorBookData=Stones." ).Code );
		Assert.Equal( "Stones.", Text( "Start", "200A" ) );
		Assert.Equal( 0, Run( "", "set", file, "tile", "Start", "200A", "flavorBookData=" ).Code );
		Assert.Equal( "", Text( "Start", "200A" ) );
	} );

	[Fact]
	public void TileExploreTrigger_CanBeSetReadRenamedAndCleared() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","trigger","go"],["add","trigger","found"],["add","tile","Start","200A"],
			["add","block",{"dataName":"Later","triggeredBy":"go","tiles":[{"tile":"301A","exploreTrigger":"found"}]}],
			["set","tile","Start","200A","exploreTrigger=found"],["rename","trigger","found","well found"]]
			""" );
		string Trigger( string block, string tile ) => (string)JObject.Parse( Run( "", "get", file, "tile", block, tile ).Out )["exploreTrigger"]!;
		Assert.Equal( "well found", Trigger( "Start", "200A" ) );
		Assert.Equal( "well found", Trigger( "Later", "301A" ) );
		Assert.NotEqual( 0, Run( "", "set", file, "tile", "Start", "200A", "exploreTrigger=nothing" ).Code );

		MustRun( file, "[['set','block','Start','isPreExplored=true']]" );
		Assert.Contains( "begins explored", Run( "", "check", file ).Out );

		Assert.Equal( 0, Run( "", "set", file, "tile", "Start", "200A", "exploreTrigger=" ).Code );
		Assert.Equal( "None", Trigger( "Start", "200A" ) );
	} );

	static void MustRun( string file, string script )
	{
		var result = Run( script.Replace( '\'', '"' ), "apply", file, "-" );
		Assert.True( result.Code == 0, result.Error );
	}

	[Fact]
	public void EveryEventType_CanBeAddedReadAndSaved() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","trigger","a"],["add","trigger","b"],
			["add","event",{"dataName":"Look","interactionType":"Text","isTokenInteraction":true}],
			["add","event",{"dataName":"Loot","interactionType":"Reward","rewardLore":2}],
			["add","event",{"dataName":"Fight","interactionType":"Threat","enemies":["OrcHunter"],"basePoolPoints":8,"groups":[{"enemy":"OrcMarauder","count":2}],"triggerDefeatedName":"a"}],
			["add","event",{"dataName":"Choose","interactionType":"Decision","choice1":"Go","choice1Trigger":"a","choice3":"Wait"}],
			["add","event",{"dataName":"Talk","interactionType":"Dialog","isTokenInteraction":true,"tokenType":"Person","c1Text":"Hello","c1Trigger":"a"}],
			["add","event",{"dataName":"Fork","interactionType":"Branch","triggerTest":"a","triggerIsSet":"Loot"}],
			["add","event",{"dataName":"Both","interactionType":"MultiEvent","eventList":["Loot","Fight"]}],
			["add","event",{"dataName":"Watch","interactionType":"Conditional","triggerList":"a,b","finishedTrigger":"b"}],
			["add","event",{"dataName":"Lever","interactionType":"Persistent","eventToActivate":"Look"}],
			["add","event",{"dataName":"Swap","interactionType":"Replace","eventToReplace":"Look","replaceWithEvent":"Talk"}],
			["add","event",{"dataName":"Gift","interactionType":"Item","items":["1"]}],
			["add","event",{"dataName":"Honour","interactionType":"Title","titles":["1"]}],
			["add","event",{"dataName":"Taint","interactionType":"Corruption","corruption":2}],
			["add","threat","20","Fight"],["add","threat","10","Loot"]]
			""" );

		var fight = JObject.Parse( Run( "", "get", file, "event", "Fight" ).Out );
		Assert.Equal( "OrcHunter", (string?)fight["enemies"]![0] );
		Assert.Equal( 2, (int)fight["groups"]![0]!["count"]! );
		Assert.True( (bool)JObject.Parse( Run( "", "get", file, "event", "Choose" ).Out )["isThreeChoices"]! );
		Assert.False( (bool)JObject.Parse( Run( "", "get", file, "event", "Both" ).Out )["usingTriggers"]! );
		// The app reads page 0 of these without checking there is one.
		Assert.Equal( "", (string?)JObject.Parse( Run( "", "get", file, "event", "Loot" ).Out )["eventBookData"] );
		var threats = Run( "", "list", file, "threats" ).Out;
		Assert.True( threats.IndexOf( "Loot", StringComparison.Ordinal ) < threats.IndexOf( "Fight", StringComparison.Ordinal ) );
		foreach ( var name in EventFields.Types.Keys.Where( k => k != "StatTest" ) )
			Assert.Contains( name, Run( "", "list", file, "events" ).Out );
	} );

	[Fact]
	public void RenameAndRemove_KeepReferencesInStep() => WithScenario( file =>
	{
		MustRun( file, """
			[["add","trigger","door"],
			["add","event",{"dataName":"Key","interactionType":"Text","isTokenInteraction":true,"triggerAfterName":"door"}],
			["add","event",{"dataName":"Many","interactionType":"MultiEvent","triggerList":["door"]}],
			["add","tile","Start","200A"],["add","token","Start","200A","Key","--triggered-by","door"],
			["rename","trigger","door","gate"],["rename","event","Key","Iron Key"]]
			""" );
		Assert.Contains( "gate", Run( "", "get", file, "event", "Many" ).Out );
		Assert.Contains( "Iron Key  [appears on: gate]", Run( "", "list", file, "tokens" ).Out );
		Assert.Contains( "a token on", Run( "", "refs", file, "event", "Iron Key" ).Out );

		Assert.Equal( 2, Run( "", "remove", file, "event", "Iron Key" ).Code );
		Assert.Equal( 0, Run( "", "remove", file, "event", "Iron Key", "--force" ).Code );
		Assert.Equal( "", Run( "", "list", file, "tokens" ).Out.Trim() );
		Assert.Equal( 0, Run( "", "remove", file, "trigger", "gate", "--force" ).Code );
		Assert.DoesNotContain( "gate", Run( "", "get", file, "event", "Many" ).Out );
	} );

	[Fact]
	public void FailedScript_SavesNothing() => WithScenario( file =>
	{
		var before = File.ReadAllText( file );
		var result = Run( """[["add","trigger","x"],["add","threat","5","Nobody"]]""", "apply", file, "-" );
		Assert.Equal( 2, result.Code );
		Assert.Contains( "Step 2", result.Error );
		Assert.Equal( before, File.ReadAllText( file ) );
	} );
}
