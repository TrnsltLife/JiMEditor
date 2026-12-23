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
}
