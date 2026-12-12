using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using Xunit;
using YiffBrowser.BaseFramework.Converters;

namespace YiffBrowser.E621.Tests;

public class NullImageSourceConverterTests {
	private static readonly NullImageSourceConverter Converter = new();

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void Null_or_blank_is_unset(string? value) {
		object result = Converter.Convert(value, typeof(object), null, CultureInfo.InvariantCulture);
		Assert.Same(DependencyProperty.UnsetValue, result);
	}

	[Fact]
	public void Url_string_passes_through() {
		const string url = "https://example.com/preview.jpg";
		object result = Converter.Convert(url, typeof(object), null, CultureInfo.InvariantCulture);
		Assert.Equal(url, result);
	}

	[Fact]
	public void ImageSource_passes_through() {
		BitmapImage image = new();
		object result = Converter.Convert(image, typeof(object), null, CultureInfo.InvariantCulture);
		Assert.Same(image, result);
	}
}
