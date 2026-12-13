using RW.Common.Helpers;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.E621.Converters;

public class UrlIconConverter : IValueConverter {
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
		if (value is string url) {
			if (url.IsBlank()) {
				return DependencyProperty.UnsetValue;
			}

			//todo : twitter just change its name to x

			string _url = url.TrimmedSafeString();
			if (_url.StartsWith("https://")) {
				_url = _url[8..];
			} else if (_url.StartsWith("http://")) {
				_url = _url[7..];
			}

			string path = string.Empty;
			if (_url.Contains("tumblr")) {//something.tumblr.com
				path = IconResources.Sites.tumblr_PNG;
			}
			if (_url.StartsWith("twitter") || _url.StartsWith("www.twitter") || _url.StartsWith("pbs.twimg")) {
				path = IconResources.Sites.Twitter_PNG;
			} else if (_url.StartsWith("www.furaffinity") || _url.StartsWith("furaffinity") || _url.StartsWith("d.furaffinity")) {
				path = IconResources.Sites.Furaffinity_PNG;
			} else if (_url.StartsWith("www.deviantart") || _url.StartsWith("deviantart")) {
				path = IconResources.Sites.DeviantArt_PNG;
			} else if (_url.StartsWith("www.inkbunny") || _url.StartsWith("inkbunny")) {
				path = IconResources.Sites.InkBunny_PNG;
			} else if (_url.StartsWith("www.weasyl.com") || _url.StartsWith("weasyl.com")) {
				path = IconResources.Sites.weasyl_PNG;
			} else if (_url.StartsWith("www.pixiv") || _url.StartsWith("pixiv")) {
				path = IconResources.Sites.Pixiv_PNG;
			} else if (_url.StartsWith("www.instagram") || _url.StartsWith("instagram")) {
				path = IconResources.Sites.Instagram_PNG;
			} else if (_url.StartsWith("www.patreon") || _url.StartsWith("patreon")) {
				path = IconResources.Sites.Patreon_PNG;
			} else if (_url.StartsWith("www.subscribestar") || _url.StartsWith("subscribestar")) {
				path = IconResources.Sites.SubscribeStar_PNG;
			} else if (_url.StartsWith("mega")) {
				path = IconResources.Sites.Mega_PNG;
			} else if (_url.StartsWith("furrynetwork")) {
				path = IconResources.Sites.FurryNetwork_PNG;
			} else if (_url.StartsWith("t.me")) {
				path = IconResources.Sites.Telegram_PNG;
			} else if (_url.StartsWith("newgrounds") || _url.StartsWith("www.newgrounds")) {
				path = IconResources.Sites.NewGrounds_PNG;
			}

			return string.IsNullOrEmpty(path) ? DependencyProperty.UnsetValue : path;
		}

		return DependencyProperty.UnsetValue;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
