import { openQrScanner } from "./qr-scanner.js";

const menuToggle = document.querySelector("[data-menu-toggle]");
const sidebar = document.getElementById("sidebar");
if (menuToggle && sidebar) {
    menuToggle.addEventListener("click", () => {
        const open = sidebar.classList.toggle("open");
        menuToggle.setAttribute("aria-expanded", open ? "true" : "false");
    });
}

document.addEventListener("submit", (event) => {
    const form = event.target;
    if (!(form instanceof HTMLFormElement)) {
        return;
    }

    const confirmText = form.getAttribute("data-confirm");
    if (confirmText && !window.confirm(confirmText)) {
        event.preventDefault();
        return;
    }

    if (form.hasAttribute("data-submit-once")) {
        if (form.dataset.submitted === "1") {
            event.preventDefault();
            return;
        }

        form.dataset.submitted = "1";
        window.setTimeout(() => {
            form.querySelectorAll("button[type=submit], button:not([type])").forEach((button) => {
                button.disabled = true;
            });
        }, 0);
    }
});

document.addEventListener("click", async (event) => {
    const target = event.target instanceof Element ? event.target : null;
    if (!target) {
        return;
    }

    const copyButton = target.closest("[data-copy-target]");
    if (copyButton) {
        const selector = copyButton.getAttribute("data-copy-target");
        const source = selector ? document.querySelector(selector) : null;
        if (source) {
            const text = source.tagName === "UL"
                ? Array.from(source.querySelectorAll("li")).map((item) => item.textContent.trim()).join("\n")
                : source.textContent.trim();
            await copyText(text);
            flashButton(copyButton, "کپی شد");
        }
        return;
    }

    const downloadButton = target.closest("[data-download-target]");
    if (downloadButton) {
        const selector = downloadButton.getAttribute("data-download-target");
        const source = selector ? document.querySelector(selector) : null;
        if (source) {
            const text = source.tagName === "UL"
                ? Array.from(source.querySelectorAll("li")).map((item) => item.textContent.trim()).join("\n")
                : source.textContent.trim();
            const name = downloadButton.getAttribute("data-download-name") || "taskflow.txt";
            const blob = new Blob([text + "\n"], { type: "text/plain;charset=utf-8" });
            const url = URL.createObjectURL(blob);
            const anchor = document.createElement("a");
            anchor.href = url;
            anchor.download = name;
            document.body.appendChild(anchor);
            anchor.click();
            anchor.remove();
            URL.revokeObjectURL(url);
        }
        return;
    }

    const dialogButton = target.closest("[data-dialog-open]");
    if (dialogButton) {
        const id = dialogButton.getAttribute("data-dialog-open");
        const dialog = id ? document.getElementById(id) : null;
        if (dialog && typeof dialog.showModal === "function") {
            dialog.showModal();
        }
        return;
    }

    const scanButton = target.closest("[data-qr-scan]");
    if (scanButton) {
        const inputId = scanButton.getAttribute("data-qr-scan");
        if (inputId) {
            await openQrScanner(inputId);
        }
    }
});

async function copyText(text) {
    try {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(text);
            return;
        }
    } catch {
        // fall through to legacy copy
    }

    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "readonly");
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();
    try {
        document.execCommand("copy");
    } catch {
        // ignore
    }
    area.remove();
}

function flashButton(button, label) {
    const original = button.textContent;
    button.textContent = label;
    window.setTimeout(() => {
        button.textContent = original;
    }, 1400);
}
