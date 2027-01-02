namespace YiffBrowser.FurAffinity.Services;

/// <summary>
/// Builds gentle dark/light theme synchronization CSS injected into FurAffinity pages.
/// Never blocks, hides, or interferes with site advertisements.
/// </summary>
internal static class FaThemeCssProvider {
	public const string StyleElementId = "yb-fa-theme-sync";

	public static string BuildInjectionScript(bool enabled, bool isDarkTheme) {
		if (!enabled) {
			return "(function(){var el=document.getElementById('" + StyleElementId + "');if(el){el.remove();}return true;})()";
		}

		string css = isDarkTheme
			? "html,body{background-color:#181a1f !important;color:#e4e6eb !important;}" +
			  "section,main,.section-body,.submission-content,.submission-description,.gallery-section{background-color:#1e2128 !important;color:#e4e6eb !important;border-color:#2e333d !important;}" +
			  "input,textarea,select{background-color:#252932 !important;color:#e4e6eb !important;border-color:#3a404c !important;}"
			: "";

		if (css.Length == 0) {
			return "(function(){var el=document.getElementById('" + StyleElementId + "');if(el){el.remove();}return true;})()";
		}

		string escapedCss = css.Replace("\\", "\\\\").Replace("'", "\\'");
		return "(function(){" +
			"var el=document.getElementById('" + StyleElementId + "');" +
			"if(!el){el=document.createElement('style');el.id='" + StyleElementId + "';(document.head||document.documentElement).appendChild(el);}" +
			"el.textContent='" + escapedCss + "';" +
			"return true;" +
			"})()";
	}
}
