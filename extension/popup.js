const HOST_NAME = "com.bytesplit.native";

document.addEventListener("DOMContentLoaded", () => {
  const chkAutoCapture = document.getElementById("chkAutoCapture");
  const statusBox = document.getElementById("statusBox");
  const extIdText = document.getElementById("extIdText");
  const btnCopyId = document.getElementById("btnCopyId");

  if (extIdText) {
    extIdText.textContent = `ID: ${chrome.runtime.id}`;
  }

  if (chkAutoCapture) {
    chrome.storage.local.get({ captureEnabled: true }, (data) => {
      chkAutoCapture.checked = Boolean(data.captureEnabled);
    });

    chkAutoCapture.addEventListener("change", () => {
      chrome.storage.local.set({ captureEnabled: chkAutoCapture.checked });
    });
  }

  if (btnCopyId) {
    btnCopyId.addEventListener("click", async () => {
      try {
        await navigator.clipboard.writeText(chrome.runtime.id);
        btnCopyId.textContent = "Tersalin!";
        setTimeout(() => {
          btnCopyId.textContent = "Salin ID";
        }, 1500);
      } catch {
        btnCopyId.textContent = "Gagal";
      }
    });
  }

  function checkDesktopHost() {
    if (!statusBox) return;
    statusBox.className = "status";
    statusBox.textContent = "Memeriksa koneksi ke ByteSplit Desktop...";

    chrome.runtime.sendNativeMessage(HOST_NAME, { action: "ping" }, (response) => {
      if (chrome.runtime.lastError) {
        statusBox.className = "status err";
        statusBox.textContent = `Gagal konek (${chrome.runtime.lastError.message}). Pastikan ID sudah didaftarkan di ByteSplit.`;
        return;
      }

      if (response && response.ok) {
        chrome.action.setBadgeText({ text: "" });
        statusBox.className = "status ok";
        statusBox.textContent = "Terhubung ke ByteSplit Desktop.";
      } else {
        const reason = response && response.error ? response.error : "Host tidak merespons.";
        statusBox.className = "status err";
        statusBox.textContent = `Tidak terhubung: ${reason}`;
      }
    });
  }

  checkDesktopHost();
});