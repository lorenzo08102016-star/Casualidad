const REPOSITORY = "lorenzo08102016-star/Casualidad";
const RELEASES_API = "https://api.github.com/repos/" + REPOSITORY + "/releases/latest";

const versionElement = document.getElementById("release-version");
const detailsElement = document.getElementById("release-details");
const downloadButton = document.getElementById("download-button");

document.getElementById("year").textContent = new Date().getFullYear();

async function loadLatestRelease() {
  try {
    const response = await fetch(RELEASES_API, {
      headers: { Accept: "application/vnd.github+json" },
      cache: "no-store"
    });

    if (!response.ok) throw new Error("GitHub indisponible");

    const release = await response.json();
    const asset = (release.assets || []).find(item =>
      item.name === "Casualidad-Installer-win-x64.zip"
    );

    if (!asset) throw new Error("Archive non trouvée");

    const published = release.published_at
      ? new Intl.DateTimeFormat("fr-FR", { dateStyle: "long" }).format(new Date(release.published_at))
      : "Date non communiquée";

    versionElement.textContent = release.tag_name || "Dernière version";
    detailsElement.textContent = "Publiée le " + published + " · " +
      (asset.size / (1024 * 1024)).toFixed(1).replace(".", ",") + " Mo";

    downloadButton.href = asset.browser_download_url;
    downloadButton.removeAttribute("aria-disabled");
    downloadButton.textContent = "Télécharger l’installateur Windows ↓";
    downloadButton.setAttribute("aria-label", "Télécharger l’installateur " + (release.tag_name || "Casualidad") + " pour Windows");
  } catch (error) {
    versionElement.textContent = "Téléchargement temporairement indisponible";
    detailsElement.textContent = "Réessaie dans quelques instants.";
    downloadButton.href = "#telechargement";
    downloadButton.setAttribute("aria-disabled", "true");
    downloadButton.textContent = "Téléchargement indisponible";
  }
}

loadLatestRelease();