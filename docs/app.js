(() => {
	"use strict";

	const REPO = "RainbowWolfer/YiffBrowser";
	const RELEASE_API = `https://api.github.com/repos/${REPO}/releases/latest`;
	const ALLOWED_PREFIX = `https://github.com/${REPO}/`;

	function isSafeRepoUrl(url) {
		return typeof url === "string" && url.startsWith(ALLOWED_PREFIX);
	}

	function formatSizeMb(bytes) {
		if (!Number.isFinite(bytes) || bytes <= 0) {
			return "";
		}
		return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
	}

	function formatDate(iso) {
		if (!iso) {
			return "";
		}
		const date = new Date(iso);
		if (Number.isNaN(date.getTime())) {
			return "";
		}
		return new Intl.DateTimeFormat("en-US", {
			year: "numeric",
			month: "short",
			day: "numeric",
		}).format(date);
	}

	function classifyAsset(name) {
		if (typeof name !== "string") {
			return null;
		}
		if (name === "SHA256SUMS.txt") {
			return "checksums";
		}
		let arch = null;
		if (name.includes("_Win64_")) {
			arch = "Win64";
		} else if (name.includes("_ARM64_")) {
			arch = "ARM64";
		}
		if (!arch) {
			return null;
		}

		let edition = null;
		if (name.endsWith("_Installer.exe")) {
			edition = "Installer";
		} else if (name.endsWith("_Portable.zip")) {
			edition = "Portable";
		}
		if (!edition) {
			return null;
		}

		const runtime = name.includes("_SelfContained_") ? "SelfContained" : "FxDep";

		return `${arch}-${edition}-${runtime}`;
	}

	async function detectPreferredArch() {
		try {
			if (navigator.userAgentData && typeof navigator.userAgentData.getHighEntropyValues === "function") {
				const hints = await navigator.userAgentData.getHighEntropyValues(["architecture"]);
				if (typeof hints.architecture === "string" && hints.architecture.toLowerCase().startsWith("arm")) {
					return "ARM64";
				}
			}
		} catch {
			// Ignore browser privacy restrictions and default to Win64.
		}
		return "Win64";
	}

	function applyRelease(release, preferredArch) {
		const tag = typeof release.tag_name === "string" ? release.tag_name : "";
		if (!tag) {
			return;
		}

		const pillLink = document.getElementById("release-pill");
		const pillText = document.getElementById("release-pill-text");
		const statusLine = document.getElementById("release-status");
		const releasePageLink = document.getElementById("release-page-link");
		const checksumsLink = document.getElementById("checksums-link");
		const primaryBtn = document.getElementById("primary-download-btn");
		const primaryLabel = document.getElementById("primary-download-label");

		if (pillText) {
			pillText.textContent = `Latest release: ${tag}`;
		}
		if (pillLink && isSafeRepoUrl(release.html_url)) {
			pillLink.href = release.html_url;
		}
		if (releasePageLink && isSafeRepoUrl(release.html_url)) {
			releasePageLink.href = release.html_url;
		}

		const formattedDate = formatDate(release.published_at);
		if (statusLine && formattedDate) {
			statusLine.textContent = `Released ${formattedDate} · Windows 10 / 11 · x64 and ARM64 · MIT license`;
		}

		const assets = Array.isArray(release.assets) ? release.assets : [];
		const bySlot = new Map();

		for (const asset of assets) {
			if (!asset || !isSafeRepoUrl(asset.browser_download_url)) {
				continue;
			}
			const slot = classifyAsset(asset.name);
			if (!slot) {
				continue;
			}
			bySlot.set(slot, asset);

			if (slot === "checksums") {
				if (checksumsLink) {
					checksumsLink.href = asset.browser_download_url;
				}
				continue;
			}

			const link = document.querySelector(`[data-slot="${slot}"]`);
			if (link) {
				link.href = asset.browser_download_url;
				const sizeText = formatSizeMb(asset.size);
				const sizeEl = link.querySelector(".dl-size");
				if (sizeEl && sizeText) {
					sizeEl.textContent = sizeText;
				}
			}
		}

		const preferredSlot = `${preferredArch}-Installer-FxDep`;
		const fallbackSlot = "Win64-Installer-FxDep";
		const primaryAsset = bySlot.get(preferredSlot) || bySlot.get(fallbackSlot);
		if (primaryBtn && primaryLabel && primaryAsset) {
			primaryBtn.href = primaryAsset.browser_download_url;
			const archLabel = bySlot.has(preferredSlot) ? preferredArch : "Win64";
			primaryLabel.textContent = `Download ${tag} · ${archLabel === "ARM64" ? "ARM64" : "x64"} installer`;
		}
	}

	async function hydrateLatestRelease() {
		const preferredArch = await detectPreferredArch();
		if (preferredArch === "ARM64") {
			const armLink = document.querySelector('[data-slot="ARM64-Installer-FxDep"]');
			const primaryBtn = document.getElementById("primary-download-btn");
			const primaryLabel = document.getElementById("primary-download-label");
			if (armLink && primaryBtn && primaryLabel) {
				primaryBtn.href = armLink.href;
				primaryLabel.textContent = primaryLabel.textContent.replace("x64", "ARM64");
			}
		}

		try {
			const response = await fetch(RELEASE_API, {
				headers: { Accept: "application/vnd.github+json" },
			});
			if (!response.ok) {
				return;
			}
			const data = await response.json();
			applyRelease(data, preferredArch);
		} catch {
			// Keep static fallback links working cleanly when offline or rate-limited.
		}
	}

	function wireLightbox() {
		const dialog = document.getElementById("lightbox-dialog");
		const img = document.getElementById("lightbox-image");
		const caption = document.getElementById("lightbox-caption");
		if (!dialog || !img || !caption || typeof dialog.showModal !== "function") {
			return;
		}

		let lastTrigger = null;

		for (const trigger of document.querySelectorAll("[data-lightbox-src]")) {
			trigger.addEventListener("click", () => {
				const src = trigger.getAttribute("data-lightbox-src");
				const text = trigger.getAttribute("data-lightbox-caption") || "";
				if (!src) {
					return;
				}
				lastTrigger = trigger;
				img.src = src;
				img.alt = text;
				caption.textContent = text;
				dialog.showModal();
			});
		}

		dialog.addEventListener("click", (event) => {
			if (event.target === dialog) {
				dialog.close();
			}
		});

		dialog.addEventListener("close", () => {
			if (lastTrigger) {
				lastTrigger.focus();
				lastTrigger = null;
			}
		});
	}

	wireLightbox();
	hydrateLatestRelease();
})();
