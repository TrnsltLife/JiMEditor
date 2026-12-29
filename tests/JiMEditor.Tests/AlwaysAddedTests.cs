using System.Linq;
using JiME;
using Newtonsoft.Json;
using Xunit;

namespace JiMEditor.Avalonia.Tests;

public class AlwaysAddedTests
{
	[Fact]
	public void Flag_IsSavedAndCopied() => ModelTestEnvironment.RunInSta( () =>
	{
		ModelTestEnvironment.SetupMinimalUtilsForModelTests();

		var source = new TextInteraction( "Clue GRP1" ) { isTokenInteraction = true, isAlwaysAdded = true };
		var copy = new TextInteraction( "Other" );
		source.CloneInto( copy );
		Assert.True( copy.isAlwaysAdded );
		Assert.True( JsonConvert.DeserializeObject<TextInteraction>( JsonConvert.SerializeObject( source ) )!.isAlwaysAdded );
		Assert.False( new TextInteraction( "New" ).isAlwaysAdded );
	} );

	[Fact]
	public void ErrorCheck_SaysWhereTheEventGoesAndWhenItWillNotFit() => ModelTestEnvironment.RunInSta( () =>
	{
		ModelTestEnvironment.SetupMinimalUtilsForModelTests();

		var s = new Scenario( "Test" );
		foreach ( var name in new[] { "One GRP1", "Two GRP1", "Lost GRP2" } )
			s.interactionObserver.Add( new TextInteraction( name ) { isTokenInteraction = true, isAlwaysAdded = true } );
		foreach ( var (name, tile) in new[] { ("Later", 101), ("Start", 100) } )
		{
			var chapter = new Chapter( name ) { usesRandomGroups = true, randomInteractionGroup = "GRP1", randomInteractionGroupCount = 1, isDynamic = name == "Start" };
			chapter.tileObserver.Add( new HexTile( tile ) );
			s.chapterObserver.Add( chapter );
		}

		var checker = new ErrorChecker();
		checker.CheckErrors( s );

		Assert.Contains( "It will go in \"Start\"", checker.Errors );
		Assert.Contains( "which is dynamic", checker.Errors );
		Assert.Contains( "places all 2", checker.Errors );
		Assert.Contains( "1 free token spaces", checker.Errors );
		Assert.Contains( "no tile block uses its group", checker.Errors );
		Assert.DoesNotContain( "\"Later\" places", checker.Errors );
	} );
}
