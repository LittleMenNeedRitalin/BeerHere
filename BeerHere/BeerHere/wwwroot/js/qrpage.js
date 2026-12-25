// Saves the QR code as an SVG sticker: the code on white with the name above and a line below. It is a vector picture, so a sticker printer can print it at any size.
export function saveSvg(elementId, fileName) {
    const svg = document.querySelector('#' + elementId + ' svg');
    if (!svg) return;
    const box = svg.getAttribute('viewBox') || '0 0 100 100';
    const inner = svg.innerHTML;
    const sticker =
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 1200" width="1000" height="1200" font-family="Arial, Helvetica, sans-serif">' +
        '<rect width="1000" height="1200" rx="90" fill="#ffffff"/>' +
        '<text x="500" y="150" font-size="120" font-weight="700" text-anchor="middle" fill="#111111">BeerHere</text>' +
        '<svg x="100" y="210" width="800" height="800" viewBox="' + box + '">' + inner + '</svg>' +
        '<text x="500" y="1110" font-size="64" text-anchor="middle" fill="#111111">Skanna och häng med</text>' +
        '</svg>';
    const url = URL.createObjectURL(new Blob([sticker], { type: 'image/svg+xml' }));
    const a = document.createElement('a');
    a.href = url; a.download = fileName; document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 2000);
}

export function print() { window.print(); }
