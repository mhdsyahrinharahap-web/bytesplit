const HOST_NAME = "com.bytesplit.native";
const recentCaptures = new Map();

async function isCaptureEnabled() {
  const data = await chrome.storage.local.get({ captureEnabled: true });
  return Boolean(data.captureEnabled);
}

function isSupportedHttpUrl(rawUrl) {
  if (!rawUrl || typeof rawUrl !== "string") return false;
  try {
    const parsed = new URL(rawUrl);
    return parsed.protocol === "http:" || parsed.protocol === "https:";
  } catch {
    return false;
  }
}

function isDuplicateRecentUrl(url) {
  const now = Date.now();
  for (const [key, ts] of recentCaptures.entries()) {
    if (now - ts > 3000) recentCaptures.delete(key);
  }
  if (recentCaptures.has(url)) return true;
  recentCaptures.set(url, now);
  return false;
}

async function buildCookieHeader(targetUrl) {
  try {
    const cookies = await chrome.cookies.getAll({ url: targetUrl });
    if (!cookies || cookies.length === 0) return "";
    return cookies.map((c) => `${c.name}=${c.value}`).join("; ");
  } catch {
    return "";
  }
}

function sendToNativeHost(payload) {
  return new Promise((resolve) => {
    let settled = false;
    const timer = setTimeout(() => {
      if (!settled) {
        settled = true;
        resolve({ ok: false, error: "Batas waktu koneksi host habis (4 detik)." });
      }
    }, 4000);

    chrome.runtime.sendNativeMessage(HOST_NAME, payload, (response) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);

      if (chrome.runtime.lastError) {
        resolve({ ok: false, error: chrome.runtime.lastError.message });
        return;
      }
      resolve(response || { ok: false, error: "Respons kosong dari host." });
    });
  });
}

chrome.downloads.onCreated.addListener(async (item) => {
  if (!(await isCaptureEnabled())) return;

  const targetUrl = item.finalUrl || item.url;
  if (!isSupportedHttpUrl(targetUrl)) return;
  if (isDuplicateRecentUrl(targetUrl)) return;

  try {
    await chrome.downloads.pause(item.id);
  } catch { }

  const cookieHeader = await buildCookieHeader(targetUrl);
  const suggestedName = item.filename
    ? item.filename.split(/[\\/]/).pop()
    : "";

  const payload = {
    action: "download",
    url: targetUrl,
    referrer: item.referrer || "",
    userAgent: navigator.userAgent || "",
    cookie: cookieHeader,
    fileName: suggestedName || "",
    fileSize: typeof item.fileSize === "number" && item.fileSize > 0 ? item.fileSize : 0
  };

  const result = await sendToNativeHost(payload);

  if (result && result.ok) {
    chrome.action.setBadgeText({ text: "" });
    try {
      await chrome.downloads.cancel(item.id);
      await chrome.downloads.erase({ id: item.id });
    } catch { }
  } else {
    chrome.action.setBadgeBackgroundColor({ color: "#DC2626" });
    chrome.action.setBadgeText({ text: "!" });
    await new Promise((r) => setTimeout(r, 350));
    try {
      await chrome.downloads.resume(item.id);
    } catch { }
  }
});