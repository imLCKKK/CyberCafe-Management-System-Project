import QRCode from 'qrcode';

// The provider checkout URL is opaque; render it as-is and never decode or rebuild it.
export function createOrderPaymentQr(paymentUrl) {
  if (typeof paymentUrl !== 'string' || !paymentUrl.trim()) return null;
  try {
    const { modules } = QRCode.create(paymentUrl, { errorCorrectionLevel: 'M' });
    const paths = [];
    for (let row = 0; row < modules.size; row++) {
      for (let column = 0; column < modules.size;) {
        if (!modules.get(row, column)) { column++; continue; }
        const start = column;
        while (column < modules.size && modules.get(row, column)) column++;
        const width = column - start;
        paths.push(`M${start + 4} ${row + 4}h${width}v1h-${width}z`);
      }
    }
    return { size: modules.size + 8, path: paths.join('') };
  } catch { return null; }
}
