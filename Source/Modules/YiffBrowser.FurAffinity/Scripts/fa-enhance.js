function ybFaResolveUrl(href, baseUrl) {
	if (!href) {
		return null;
	}
	try {
		return new URL(href, baseUrl).href;
	} catch (e) {
		return null;
	}
}

function ybFaGetSubmissionId(url) {
	if (!url) {
		return "";
	}
	var match = String(url).match(/\/view\/(\d+)/i);
	return match ? match[1] : "";
}

function ybFaOriginalFilename(filename, username) {
	if (!filename) {
		return "";
	}
	var usrIndex = username ? filename.indexOf(username) : -1;
	var dotIndex = filename.indexOf(".");
	if (usrIndex !== -1) {
		return filename.substring(usrIndex + username.length + 1);
	}
	if (dotIndex !== -1) {
		return filename.substring(dotIndex + 1);
	}
	return filename;
}

function ybFaIsVerificationPage() {
	if (document.getElementById("challenge-running") ||
		document.getElementById("cf-challenge-running") ||
		document.querySelector("form#challenge-form, iframe[src*='challenges.cloudflare.com'], div.cf-turnstile")) {
		return true;
	}
	var title = (document.title || "").trim().toLowerCase();
	if (title === "just a moment..." || title === "attention required! | cloudflare") {
		return true;
	}
	return false;
}

function ybFaDetectCurrentUser() {
	var avatarImg = document.querySelector("a.loggedin_user_avatar img");
	if (avatarImg) {
		var imgAlt = (avatarImg.getAttribute("alt") || "").trim();
		if (imgAlt && imgAlt.toLowerCase() !== "my avatar") {
			return imgAlt.replace(/^~/, "").trim();
		}
	}
	var userLinks = document.querySelectorAll("a.loggedin_user_avatar, a#my-username, #my-username a, nav#ddmenu a[href*='/user/']");
	for (var i = 0; i < userLinks.length; i++) {
		var link = userLinks[i];
		var alt = (link.getAttribute("alt") || "").trim();
		if (alt && alt.toLowerCase() !== "my avatar") {
			return alt.replace(/^~/, "").trim();
		}
		var href = link.getAttribute("href") || "";
		var m = href.match(/\/user\/([^/?#]+)/i);
		if (m && m[1]) {
			return decodeURIComponent(m[1]).replace(/^~/, "").trim();
		}
	}
	var myUser = document.querySelector("#my-username, a#my-username");
	if (myUser) {
		var txt = (myUser.textContent || "").trim();
		var myFaMatch = txt.match(/^My\s+FA\s*\(\s*([^)]+?)\s*\)$/i);
		if (myFaMatch && myFaMatch[1]) {
			return myFaMatch[1].replace(/^~/, "").trim();
		}
		var cleaned = txt.replace(/^~/, "").trim();
		if (cleaned && cleaned.length <= 40) {
			return cleaned;
		}
	}
	return null;
}

function ybFaIncrementListUrl(pageUrl) {
	var url;
	try {
		url = new URL(pageUrl);
	} catch (e) {
		return null;
	}
	var path = url.pathname.replace(/\/+$/, "") || "/";
	var folderMatch = path.match(/^\/(gallery|scraps)\/([^/]+)\/folder\/(\d+)\/([^/]+)(?:\/(\d+))?$/i);
	if (folderMatch) {
		var nextFolderPage = parseInt(folderMatch[5] || "1", 10) + 1;
		url.pathname = "/" + folderMatch[1] + "/" + folderMatch[2] + "/folder/" + folderMatch[3] + "/" + folderMatch[4] + "/" + nextFolderPage + "/";
		return url.href;
	}
	var galleryMatch = path.match(/^\/(gallery|scraps)\/([^/]+)(?:\/(\d+))?$/i);
	if (galleryMatch) {
		var nextGalleryPage = parseInt(galleryMatch[3] || "1", 10) + 1;
		url.pathname = "/" + galleryMatch[1] + "/" + galleryMatch[2] + "/" + nextGalleryPage + "/";
		return url.href;
	}
	return null;
}

function ybFaHasNextControl() {
	if (document.querySelector('button[name="next_page"], input[name="next_page"], a[rel="next"], link[rel="next"]')) {
		return true;
	}
	var nodes = document.querySelectorAll("a, button, input");
	for (var i = 0; i < nodes.length; i++) {
		var el = nodes[i];
		var text = ((el.textContent || el.value || "") + "").trim();
		if (/^next(\b|[\s\d]|→|»)/i.test(text) || /^older(\b|[\s\d])/i.test(text)) {
			return true;
		}
	}
	return false;
}

function ybFaFindNextPageUrl(pageUrl) {
	var rel = document.querySelector('a[rel="next"], link[rel="next"]');
	if (rel) {
		var relHref = ybFaResolveUrl(rel.getAttribute("href") || rel.href, pageUrl);
		if (relHref && relHref !== pageUrl) {
			return relHref;
		}
	}
	var links = document.querySelectorAll("a");
	for (var i = 0; i < links.length; i++) {
		var a = links[i];
		var text = (a.textContent || "").trim();
		if (!/^next(\b|[\s\d]|→|»)/i.test(text) && !/^older(\b|[\s\d])/i.test(text)) {
			continue;
		}
		var href = ybFaResolveUrl(a.getAttribute("href") || a.href, pageUrl);
		if (href && href.indexOf("/view/") === -1 && href !== pageUrl) {
			return href;
		}
	}
	if (!ybFaHasNextControl()) {
		return null;
	}
	return ybFaIncrementListUrl(pageUrl);
}

function ybFaParsePage() {
	var pageUrl = location.href;
	var anchors = document.querySelectorAll("figure figcaption a[href*='/view/'], figure a[href*='/view/']");
	var list = [];
	var seen = {};
	for (var i = 0; i < anchors.length; i++) {
		var a = anchors[i];
		var href = ybFaResolveUrl(a.getAttribute("href") || a.href, pageUrl);
		var id = ybFaGetSubmissionId(href);
		if (!id || seen[id]) {
			continue;
		}
		seen[id] = true;
		var fig = a.closest("figure");
		var img = fig ? fig.querySelector("img") : null;
		var titleEl = fig ? fig.querySelector("figcaption p a[href*='/view/']") : null;
		var thumbUrl = img ? ybFaResolveUrl(img.getAttribute("src") || "", pageUrl) : "";
		var blocked = fig ? fig.querySelector("img.blocked-content") : null;
		list.push({
			url: href,
			submissionId: id,
			title: titleEl ? (titleEl.textContent || "").trim() : "",
			thumbUrl: thumbUrl || "",
			hasContentWarning: !!blocked
		});
	}
	return {
		list: list,
		nextPageUrl: ybFaFindNextPageUrl(pageUrl),
		currentUser: ybFaDetectCurrentUser(),
		isVerificationPage: ybFaIsVerificationPage(),
		pageUrl: pageUrl
	};
}

function ybFaFindDownloadAnchor() {
	return (
		document.querySelector(".submission-sidebar .buttons .download a") ||
		document.querySelector(".actions a[href^='//d.furaffinity.net/download/art/']") ||
		document.querySelector(".actions a[href^='//d.furaffinity.net/art/']") ||
		document.querySelector(".submission-controls-upper a[href^='//d.furaffinity.net/download/art/']") ||
		document.querySelector(".submission-controls-upper a[href^='//d.furaffinity.net/art/']") ||
		document.querySelector(".submission-controls-upper a[href*='d.furaffinity.net']") ||
		document.querySelector("#submission-options a[href^='//d.furaffinity.net/art/']") ||
		document.querySelector("#submission-options a[href*='d.furaffinity.net']") ||
		document.querySelector("a[href^='https://d.furaffinity.net/download/art/']") ||
		document.querySelector("a[href^='https://d.furaffinity.net/art/']")
	);
}

function ybFaParseMedia() {
	var pageUrl = location.href;
	if (ybFaIsVerificationPage()) {
		return {
			url: "",
			submissionId: ybFaGetSubmissionId(pageUrl),
			isVerificationPage: true
		};
	}

	var button = ybFaFindDownloadAnchor();
	var url = button ? ybFaResolveUrl(button.getAttribute("href") || button.href, pageUrl) : null;
	var img = document.getElementById("submissionImg");
	var previewUrl = img
		? ybFaResolveUrl(img.getAttribute("data-preview-src") || img.getAttribute("src") || "", pageUrl)
		: null;
	if (!url && img) {
		url = ybFaResolveUrl(img.getAttribute("data-fullview-src") || img.getAttribute("src") || img.src, pageUrl);
	}
	if (!url) {
		var html = document.documentElement ? document.documentElement.innerHTML : "";
		var match =
			html.match(/href="(\/\/d\.furaffinity\.net\/[^"]+)"/i) ||
			html.match(/href="(https?:\/\/d\.furaffinity\.net\/[^"]+)"/i);
		if (match && match[1]) {
			url = ybFaResolveUrl(match[1].replace(/&amp;/g, "&"), pageUrl);
		}
	}
	if (!url) {
		return null;
	}

	var urlParts = url.split("/");
	var serviceFilename = decodeURIComponent(urlParts[urlParts.length - 1] || "");
	var dot = serviceFilename.lastIndexOf(".");
	var filename = dot >= 0 ? serviceFilename.substring(0, dot) : serviceFilename;
	var ext = dot >= 0 ? serviceFilename.substring(dot + 1) : "";

	var username = "";
	var userLink =
		document.querySelector(".submission-description-artist a[href^='/user/']") ||
		document.querySelector(".submission-id-sub-container a[href^='/user/']");
	if (userLink) {
		try {
			var userUrl = new URL(userLink.getAttribute("href") || userLink.href, pageUrl);
			var pathParts = userUrl.pathname.split("/");
			username = decodeURIComponent(pathParts[2] || "");
		} catch (e) {
			username = "";
		}
	}
	if (!username && urlParts[3] === "art") {
		username = decodeURIComponent(urlParts[4] || "");
	}
	if (!username && urlParts[3] === "download" && urlParts[4] === "art") {
		username = decodeURIComponent(urlParts[5] || "");
	}

	filename = ybFaOriginalFilename(filename, username);
	var titleEl =
		document.querySelector("div.submission-title h2") ||
		document.querySelector("div.classic-submission-title h2");
	var title = titleEl ? (titleEl.textContent || "").trim() : "";
	if (!filename) {
		filename = title;
	}
	if (!ext && previewUrl) {
		var previewName = previewUrl.split("/").pop() || "";
		var previewDot = previewName.lastIndexOf(".");
		ext = previewDot >= 0 ? previewName.substring(previewDot + 1) : "jpg";
	}

	return {
		url: url,
		previewUrl: previewUrl,
		submissionId: ybFaGetSubmissionId(pageUrl),
		author: username,
		filename: filename,
		extension: ext,
		title: title,
		hasContentWarning: !!(img && img.classList.contains("blocked-content")),
		isVerificationPage: false
	};
}

function ybFaClickDownload() {
	var button = ybFaFindDownloadAnchor();
	if (!button) {
		return false;
	}
	button.click();
	return true;
}

function ybFaEnsureOverlayStyle() {
	if (document.getElementById("yb-fa-overlay-style")) {
		return;
	}
	var style = document.createElement("style");
	style.id = "yb-fa-overlay-style";
	style.textContent =
		"figure.yb-fa-fig{position:relative;}" +
		".yb-fa-media-wrap{position:relative;display:inline-block;}" +
		".yb-fa-check{position:absolute;top:4px;left:4px;z-index:45;width:20px;height:20px;" +
		"box-sizing:border-box;border-radius:4px;background:#16a34a;pointer-events:none;" +
		"box-shadow:0 0 0 1px rgba(255,255,255,.88),0 1px 4px rgba(0,0,0,.45);}" +
		".yb-fa-check::after{content:'';position:absolute;left:6px;top:3px;width:5px;height:10px;" +
		"border:solid #fff;border-width:0 2px 2px 0;transform:rotate(45deg);}" +
		".yb-fa-actions{position:absolute;top:4px;right:4px;z-index:46;display:flex;gap:4px;opacity:0;transition:opacity 120ms ease;}" +
		"figure.yb-fa-fig:hover .yb-fa-actions,figure.yb-fa-fig:focus-within .yb-fa-actions,.yb-fa-media-wrap:hover .yb-fa-actions,.yb-fa-media-wrap:focus-within .yb-fa-actions{opacity:1;}" +
		".yb-fa-act-btn{width:24px;height:24px;border:1px solid rgba(255,255,255,.35);border-radius:4px;" +
		"background:rgba(24,26,31,.82);color:#fff;cursor:pointer;display:flex;align-items:center;justify-content:center;padding:0;font-size:12px;line-height:1;}" +
		".yb-fa-act-btn:hover{background:#2563eb;border-color:#2563eb;}";
	(document.head || document.documentElement).appendChild(style);
}

function ybFaFigureId(fig) {
	var idAttr = fig.id || "";
	if (idAttr.indexOf("sid-") === 0) {
		return idAttr.slice(4);
	}
	var a = fig.querySelector("a[href*='/view/']");
	return ybFaGetSubmissionId(a ? a.getAttribute("href") || a.href : "");
}

function ybFaPostMessage(payload) {
	try {
		if (window.chrome && window.chrome.webview && window.chrome.webview.postMessage) {
			window.chrome.webview.postMessage(payload);
		}
	} catch (e) {
	}
}

function ybFaApplyFigureEnhancements() {
	var downloadedMap = window.__ybFaDownloadedIds || {};
	var figures = document.querySelectorAll("figure");
	var marked = 0;

	for (var i = 0; i < figures.length; i++) {
		var fig = figures[i];
		var id = ybFaFigureId(fig);
		if (!id) {
			continue;
		}
		fig.classList.add("yb-fa-fig");
		var mediaLink = fig.querySelector("b > u > a");
		var host = (mediaLink && mediaLink.querySelector("img")) ? mediaLink : fig;
		if (host !== fig) {
			host.classList.add("yb-fa-media-wrap");
		}

		var existingCheck = fig.querySelector(".yb-fa-check");
		if (downloadedMap[id]) {
			if (!existingCheck) {
				var badge = document.createElement("span");
				badge.className = "yb-fa-check";
				badge.setAttribute("title", "Downloaded");
				host.insertBefore(badge, host.firstChild);
			} else if (existingCheck.parentElement !== host) {
				host.insertBefore(existingCheck, host.firstChild);
			}
			marked++;
		} else if (existingCheck) {
			existingCheck.remove();
		}

		if (!fig.querySelector(".yb-fa-actions")) {
			(function (targetFig, targetHost, submissionId) {
				var bar = document.createElement("div");
				bar.className = "yb-fa-actions";

				var a = targetFig.querySelector("a[href*='/view/']");
				var pageUrl = a ? ybFaResolveUrl(a.getAttribute("href") || a.href, location.href) : "";
				var img = targetFig.querySelector("img");
				var thumbUrl = img ? ybFaResolveUrl(img.getAttribute("src") || "", location.href) : "";
				var titleEl = targetFig.querySelector("figcaption p a[href*='/view/']");
				var title = titleEl ? (titleEl.textContent || "").trim() : "";

				var previewBtn = document.createElement("button");
				previewBtn.type = "button";
				previewBtn.className = "yb-fa-act-btn";
				previewBtn.title = "Open in ImageViewer";
				previewBtn.innerHTML = "<svg width='14' height='14' viewBox='0 0 16 16' fill='none' stroke='currentColor' stroke-width='1.6'><circle cx='7' cy='7' r='4.2'/><path d='M10.2 10.2L13.5 13.5'/></svg>";
				previewBtn.addEventListener("click", function (ev) {
					ev.preventDefault();
					ev.stopPropagation();
					ybFaPostMessage({
						type: "preview",
						submissionId: submissionId,
						pageUrl: pageUrl || "",
						title: title,
						thumbUrl: thumbUrl || ""
					});
				});

				var dlBtn = document.createElement("button");
				dlBtn.type = "button";
				dlBtn.className = "yb-fa-act-btn";
				dlBtn.title = "Queue download";
				dlBtn.innerHTML = "<svg width='14' height='14' viewBox='0 0 16 16' fill='none' stroke='currentColor' stroke-width='1.7'><path d='M8 2.5v7.5M5 7.5l3 3 3-3M3 13.5h10' stroke-linecap='round' stroke-linejoin='round'/></svg>";
				dlBtn.addEventListener("click", function (ev) {
					ev.preventDefault();
					ev.stopPropagation();
					ybFaPostMessage({
						type: "enqueue",
						submissionId: submissionId,
						pageUrl: pageUrl || "",
						title: title,
						thumbUrl: thumbUrl || ""
					});
				});

				bar.appendChild(previewBtn);
				bar.appendChild(dlBtn);
				targetHost.insertBefore(bar, targetHost.firstChild);
			})(fig, host, id);
		}
	}

	var submissionImg = document.getElementById("submissionImg");
	var currentSubId = ybFaGetSubmissionId(location.href);
	if (submissionImg && currentSubId && submissionImg.parentElement) {
		var container = submissionImg.parentElement;
		container.classList.add("yb-fa-fig");
		var subCheck = container.querySelector(".yb-fa-check");
		if (downloadedMap[currentSubId]) {
			if (!subCheck) {
				var badge2 = document.createElement("span");
				badge2.className = "yb-fa-check";
				badge2.setAttribute("title", "Downloaded");
				container.insertBefore(badge2, container.firstChild);
			}
		} else if (subCheck) {
			subCheck.remove();
		}

		if (!container.querySelector(".yb-fa-actions")) {
			var titleNode = document.querySelector("div.submission-title h2") || document.querySelector("div.classic-submission-title h2");
			var subTitle = titleNode ? (titleNode.textContent || "").trim() : "";
			var subPreview = ybFaResolveUrl(submissionImg.getAttribute("data-preview-src") || submissionImg.getAttribute("src") || "", location.href) || "";

			var subBar = document.createElement("div");
			subBar.className = "yb-fa-actions";

			var pvBtn = document.createElement("button");
			pvBtn.type = "button";
			pvBtn.className = "yb-fa-act-btn";
			pvBtn.title = "Open in ImageViewer";
			pvBtn.innerHTML = "<svg width='14' height='14' viewBox='0 0 16 16' fill='none' stroke='currentColor' stroke-width='1.6'><circle cx='7' cy='7' r='4.2'/><path d='M10.2 10.2L13.5 13.5'/></svg>";
			pvBtn.addEventListener("click", function (ev) {
				ev.preventDefault();
				ev.stopPropagation();
				ybFaPostMessage({
					type: "preview",
					submissionId: currentSubId,
					pageUrl: location.href,
					title: subTitle,
					thumbUrl: subPreview
				});
			});

			var enqBtn = document.createElement("button");
			enqBtn.type = "button";
			enqBtn.className = "yb-fa-act-btn";
			enqBtn.title = "Queue download";
			enqBtn.innerHTML = "<svg width='14' height='14' viewBox='0 0 16 16' fill='none' stroke='currentColor' stroke-width='1.7'><path d='M8 2.5v7.5M5 7.5l3 3 3-3M3 13.5h10' stroke-linecap='round' stroke-linejoin='round'/></svg>";
			enqBtn.addEventListener("click", function (ev) {
				ev.preventDefault();
				ev.stopPropagation();
				ybFaPostMessage({
					type: "enqueue",
					submissionId: currentSubId,
					pageUrl: location.href,
					title: subTitle,
					thumbUrl: subPreview
				});
			});

			subBar.appendChild(pvBtn);
			subBar.appendChild(enqBtn);
			container.insertBefore(subBar, container.firstChild);
		}
	}

	return marked;
}

function ybFaEnsureObserver() {
	if (window.__ybFaObserver) {
		return;
	}
	var scheduled = false;
	window.__ybFaObserver = new MutationObserver(function () {
		if (scheduled) {
			return;
		}
		scheduled = true;
		requestAnimationFrame(function () {
			scheduled = false;
			ybFaApplyFigureEnhancements();
		});
	});
	var root = document.body || document.documentElement;
	if (root) {
		window.__ybFaObserver.observe(root, { childList: true, subtree: true });
	}
}

function ybFaSyncDownloadedIds(ids, replaceAll) {
	ybFaEnsureOverlayStyle();
	ybFaEnsureObserver();
	if (replaceAll || !window.__ybFaDownloadedIds) {
		window.__ybFaDownloadedIds = {};
	}
	if (ids && ids.length) {
		for (var i = 0; i < ids.length; i++) {
			if (ids[i]) {
				window.__ybFaDownloadedIds[String(ids[i])] = true;
			}
		}
	}
	return ybFaApplyFigureEnhancements();
}
