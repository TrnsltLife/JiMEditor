using JiME;
using Newtonsoft.Json;
using Xunit;

namespace JiMEditor.Avalonia.Tests;

public class ChapterTests
{
	[Fact]
	public void RandomGroupCount_IsNeverNegative() => ModelTestEnvironment.RunInSta( () =>
	{
		ModelTestEnvironment.SetupMinimalUtilsForModelTests();

		Assert.Equal( 0, new Chapter( "Block" ) { randomInteractionGroupCount = -2 }.randomInteractionGroupCount );
		var loaded = JsonConvert.DeserializeObject<Chapter>( """{"dataName":"Block","randomInteractionGroupCount":-3}""" )!;
		Assert.Equal( 0, loaded.randomInteractionGroupCount );
	} );
}
