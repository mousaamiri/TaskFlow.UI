const USER_PREFIX = "taskflow:user:";
const GUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";

export function parseUserIdPayload(text) {
    if (typeof text !== "string" || !text.startsWith(USER_PREFIX)) {
        return null;
    }

    const rest = text.slice(USER_PREFIX.length);
    if (rest.length !== 36 || !GUID_PATTERN.test(rest)) {
        return null;
    }

    if (rest.toLowerCase() === EMPTY_GUID) {
        return null;
    }

    return rest.toLowerCase();
}

let dialog = null;
let video = null;
let canvas = null;
let statusNode = null;
let stream = null;
let scanTimer = null;
let targetInputId = null;
let detector = null;
let scanning = false;

function ensureElements() {
    if (dialog) {
        return true;
    }

    dialog = document.getElementById("qrScannerDialog");
    video = document.getElementById("qrScannerVideo");
    canvas = document.getElementById("qrScannerCanvas");
    statusNode = document.getElementById("qrScannerStatus");
    if (!dialog || !video || !canvas || !statusNode) {
        return false;
    }

    document.getElementById("qrScannerClose")?.addEventListener("click", close);
    document.getElementById("qrScannerStop")?.addEventListener("click", () => {
        stopCamera();
        setStatus("دوربین متوقف شد.");
    });
    const fileButton = document.getElementById("qrScannerFileButton");
    const fileInput = document.getElementById("qrScannerFile");
    fileButton?.addEventListener("click", () => fileInput?.click());
    fileInput?.addEventListener("change", handleFile);
    dialog.addEventListener("close", stopCamera);
    dialog.addEventListener("cancel", stopCamera);
    return true;
}

function setStatus(message) {
    if (statusNode) {
        statusNode.textContent = message;
    }
}

export async function openQrScanner(inputId) {
    if (!ensureElements()) {
        return;
    }

    targetInputId = inputId;
    setStatus("");
    if (!dialog.open) {
        dialog.showModal();
    }

    await startCamera();
}

async function startCamera() {
    if (!navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== "function") {
        setStatus("این مرورگر از دوربین پشتیبانی نمی‌کند. از دکمهٔ انتخاب تصویر استفاده کنید.");
        return;
    }

    if (!window.isSecureContext) {
        setStatus("دوربین فقط روی HTTPS در دسترس است. از دکمهٔ انتخاب تصویر استفاده کنید.");
        return;
    }

    try {
        stream = await navigator.mediaDevices.getUserMedia({
            video: { facingMode: { ideal: "environment" } },
            audio: false,
        });
    } catch (error) {
        const name = error && error.name ? error.name : "";
        if (name === "NotAllowedError" || name === "SecurityError") {
            setStatus("دسترسی دوربین رد شد. می‌توانید از دکمهٔ انتخاب تصویر استفاده کنید.");
        } else if (name === "NotFoundError" || name === "OverconstrainedError") {
            setStatus("دوربینی پیدا نشد. می‌توانید از دکمهٔ انتخاب تصویر استفاده کنید.");
        } else {
            setStatus("دوربین در دسترس نیست. می‌توانید از دکمهٔ انتخاب تصویر استفاده کنید.");
        }
        return;
    }

    video.srcObject = stream;
    video.hidden = false;
    try {
        await video.play();
    } catch {
        setStatus("نمایش تصویر دوربین ممکن نشد.");
        stopCamera();
        return;
    }

    scanning = true;
    setStatus("دوربین روشن است؛ QR را مقابل آن بگیرید.");
    scanTimer = window.setInterval(scanFrame, 220);
}

async function scanFrame() {
    if (!scanning || !video || video.readyState < 2) {
        return;
    }

    const width = video.videoWidth;
    const height = video.videoHeight;
    if (!width || !height) {
        return;
    }

    let text = null;
    if ("BarcodeDetector" in window) {
        try {
            detector = detector || new window.BarcodeDetector({ formats: ["qr_code"] });
            const codes = await detector.detect(video);
            if (codes && codes.length > 0) {
                text = codes[0].rawValue;
            }
        } catch {
            detector = null;
        }
    }

    if (!text) {
        text = decodeFromSource(video, width, height);
    }

    if (text) {
        handleDecoded(text);
    }
}

function decodeFromSource(source, width, height) {
    if (typeof window.jsQR !== "function") {
        return null;
    }

    const maxSide = 720;
    const scale = Math.min(1, maxSide / Math.max(width, height));
    canvas.width = Math.max(1, Math.round(width * scale));
    canvas.height = Math.max(1, Math.round(height * scale));
    const context = canvas.getContext("2d", { willReadFrequently: true });
    context.drawImage(source, 0, 0, canvas.width, canvas.height);
    const imageData = context.getImageData(0, 0, canvas.width, canvas.height);
    const result = window.jsQR(imageData.data, canvas.width, canvas.height, { inversionAttempts: "dontInvert" });
    return result ? result.data : null;
}

function handleDecoded(text) {
    const userId = parseUserIdPayload(text);
    if (!userId) {
        setStatus("QR نامعتبر است. فقط QR «نمایش QR شناسهٔ من» با قالب taskflow:user:<guid> پذیرفته می‌شود.");
        return;
    }

    const input = targetInputId ? document.getElementById(targetInputId) : null;
    if (input) {
        input.value = userId;
        input.dispatchEvent(new Event("input", { bubbles: true }));
        input.focus();
    }

    setStatus("شناسهٔ کاربر خوانده شد.");
    stopCamera();
    dialog.close();
}

async function handleFile(event) {
    const file = event.target.files && event.target.files[0];
    event.target.value = "";
    if (!file) {
        return;
    }

    let bitmap;
    try {
        bitmap = await createImageBitmap(file);
    } catch {
        setStatus("تصویر انتخاب‌شده خوانده نشد.");
        return;
    }

    let text = null;
    if ("BarcodeDetector" in window) {
        try {
            const fileDetector = new window.BarcodeDetector({ formats: ["qr_code"] });
            const codes = await fileDetector.detect(bitmap);
            if (codes && codes.length > 0) {
                text = codes[0].rawValue;
            }
        } catch {
            text = null;
        }
    }

    if (!text) {
        text = decodeFromSource(bitmap, bitmap.width, bitmap.height);
    }

    bitmap.close?.();

    if (!text) {
        setStatus("در تصویر انتخابی QR خوانایی پیدا نشد.");
        return;
    }

    handleDecoded(text);
}

function stopCamera() {
    scanning = false;
    if (scanTimer) {
        window.clearInterval(scanTimer);
        scanTimer = null;
    }

    if (stream) {
        for (const track of stream.getTracks()) {
            track.stop();
        }
        stream = null;
    }

    if (video) {
        video.srcObject = null;
        video.hidden = true;
    }
}

function close() {
    stopCamera();
    if (dialog && dialog.open) {
        dialog.close();
    }
}

window.addEventListener("pagehide", stopCamera);
document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "hidden") {
        stopCamera();
    }
});
