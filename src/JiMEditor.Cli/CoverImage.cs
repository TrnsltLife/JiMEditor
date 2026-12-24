using System;
using System.IO;
using SkiaSharp;

namespace JiMEditor.Cli;

/// <summary>Cover pictures, stored as base64 like the editor's cover image window does.</summary>
static class CoverImage
{
	const int MaxWidth = 2560, MaxHeight = 1440; // the editor's limits

	/// <summary>Reads a .png or .jpg, shrinking a large one. "none" clears the picture.</summary>
	public static string? Read( string path )
	{
		if ( path.Equals( "none", StringComparison.OrdinalIgnoreCase ) )
			return null;
		if ( Path.GetExtension( path ).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg") )
			throw new CliException( "A cover image is a .png, .jpg or .jpeg file (or none)" );
		if ( !File.Exists( path ) )
			throw new CliException( $"No such image: {path}" );

		var bytes = File.ReadAllBytes( path );
		using var picture = SKBitmap.Decode( bytes ) ?? throw new CliException( $"{path} is not a readable image" );
		if ( picture.Width <= MaxWidth && picture.Height <= MaxHeight )
			return Convert.ToBase64String( bytes );

		var scale = Math.Min( (double)MaxWidth / picture.Width, (double)MaxHeight / picture.Height );
		using var smaller = picture.Resize( new SKImageInfo( (int)Math.Round( picture.Width * scale ), (int)Math.Round( picture.Height * scale ) ), SKFilterQuality.High );
		var png = Path.GetExtension( path ).Equals( ".png", StringComparison.OrdinalIgnoreCase );
		using var encoded = smaller.Encode( png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 90 );
		return Convert.ToBase64String( encoded.ToArray() );
	}

	public static string Describe( string? stored )
	{
		if ( string.IsNullOrEmpty( stored ) )
			return "none";
		var bytes = Convert.FromBase64String( stored );
		using var picture = SKBitmap.Decode( bytes );
		return picture == null ? "unreadable image" : $"{picture.Width}x{picture.Height} image, {bytes.Length / 1024} KB";
	}
}
