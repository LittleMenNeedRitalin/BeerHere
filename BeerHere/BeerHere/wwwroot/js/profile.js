// Profile picture: the browser crops it to a small square before it is sent, so uploads stay tiny and the
// server never has to decode images from strangers.

const TARGET_BYTES = 150_000;   // its base64 form must fit the 256 KB SignalR message limit

async function toSquareJpeg(file, size) {
    // from-image applies the photo's rotation (phones store it as metadata)
    const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' });
    const side = Math.min(bitmap.width, bitmap.height);
    const out = Math.min(size, side);

    const canvas = document.createElement('canvas');
    canvas.width = out;
    canvas.height = out;
    const ctx = canvas.getContext('2d');
    ctx.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, out, out);
    bitmap.close();

    for (const quality of [0.88, 0.8, 0.7, 0.55]) {
        const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', quality));
        if (blob && blob.size <= TARGET_BYTES) return blob;
    }
    return null;
}

function toBase64(blob) {
    return new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(String(reader.result).split(',')[1]);
        reader.onerror = reject;
        reader.readAsDataURL(blob);
    });
}

// Calls dotnetRef.OnAvatarReady(base64Jpeg) when the person has picked an image, or OnAvatarFailed(message).
export function bindAvatarInput(inputId, dotnetRef, size) {
    const input = document.getElementById(inputId);
    if (!input) return;
    input.value = '';
    input.onchange = async () => {
        const file = input.files && input.files[0];
        if (!file) return;
        try {
            if (!file.type.startsWith('image/')) throw new Error('Välj en bildfil.');
            const blob = await toSquareJpeg(file, size);
            if (!blob) throw new Error('Bilden gick inte att göra tillräckligt liten.');
            await dotnetRef.invokeMethodAsync('OnAvatarReady', await toBase64(blob));
        } catch (e) {
            await dotnetRef.invokeMethodAsync('OnAvatarFailed', String(e && e.message ? e.message : e));
        } finally {
            input.value = '';
        }
    };
}

export function unbindAvatarInput(inputId) {
    const input = document.getElementById(inputId);
    if (input) input.onchange = null;
}
