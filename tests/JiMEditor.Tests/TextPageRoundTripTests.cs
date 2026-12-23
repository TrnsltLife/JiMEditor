using JiME;
using Newtonsoft.Json;
using Xunit;

namespace JiMEditor.Avalonia.Tests;

/// <summary>Loading a saved scenario must not add text pages to what was written.</summary>
public class TextPageRoundTripTests
{
	const string FlavorDefault = "Default Flavor Text\n\nplaceholder";

	static T RoundTrip<T>( T value ) =>
		JsonConvert.DeserializeObject<T>( JsonConvert.SerializeObject( value ) )!;

	[Theory]
	[InlineData( "An old well stands here." )]
	[InlineData( "" )]
	public void HexTile_ExploreText_SurvivesRepeatedRoundTrips( string text )
	{
		ModelTestEnvironment.RunInSta( () =>
		{
			ModelTestEnvironment.SetupMinimalUtilsForModelTests();

			var tile = new HexTile();
			tile.flavorBookData.pages[0] = text;

			var loaded = RoundTrip( RoundTrip( tile ) );

			Assert.Equal( new[] { text }, loaded.flavorBookData.pages );
		} );
	}

	[Fact]
	public void StartInteraction_Text_SurvivesRepeatedRoundTrips()
	{
		var start = new StartInteraction();
		start.textBookData.pages[0] = "You wake beside the road.";
		start.eventBookData.pages[0] = "The journey begins.";

		var loaded = RoundTrip( RoundTrip( start ) );

		Assert.Equal( new[] { "You wake beside the road." }, loaded.textBookData.pages );
		Assert.Equal( new[] { "The journey begins." }, loaded.eventBookData.pages );
	}

	[Theory]
	// Tile text pushed behind blank placeholders.
	[InlineData( new[] { "", "", "Old stones." }, new[] { "Old stones." } )]
	[InlineData( new[] { "", "" }, new[] { "" } )]
	// Placeholders piled up, with and without written text behind them.
	[InlineData( new[] { FlavorDefault, FlavorDefault }, new[] { FlavorDefault } )]
	[InlineData( new[] { FlavorDefault, FlavorDefault, "Written." }, new[] { "Written." } )]
	// Distinct written pages are never discarded.
	[InlineData( new[] { "First page.", "Second page." }, new[] { "First page.", "Second page." } )]
	public void DamagedPages_AreRepairedOnLoad( string[] saved, string[] expected )
	{
		var json = JsonConvert.SerializeObject( new { pages = saved } );

		var book = JsonConvert.DeserializeObject<TextBookData>( json )!;

		Assert.Equal( expected, book.pages );
	}
}
