import { parseCheckInLink } from './check-in-link';
import { decodeQr } from './qr-decoder';

const SIZE = 49;
/** A check-in code as the backend draws it: error correction level Q, one hexadecimal row each. */
const ROWS =
  '1fcad4d0cb17f 104bd7f336741 175e920dff35d 174f327feca5d 175575fdc205d 10529d4705c41 1fd555555557f 534528200 950b47c795b4 178885175f671 166689cc8efa8 c877e64cc6f4 b45b80aea9d2 98d0f368bcae f4aecf3908aa 150b9d7962c92 1b5af45234af3 198f9e82ae076 7f335b9f10e 11b9f6669cfb6 1478d4b09915f 1b92d0d6eb470 dfbcd7f695f8 1718a745fbb1c 195cd4d45975e 131fb146ca51d 3fd5bfffb5f6 922fd51dba6e f5a6a10d37bf 1ca88dad7258a 135003badd714 333204b820fc 3dcd63b4a9f5 a128fb928769 dc30bb0bd135 a96eaaa4e8d4 1671f3c0d4d51 1eaf7c92d9e72 8d692e1ae3d4 e10c6719e19f 1c593f7ffb5fb 141dc653d1a 1fcbe2d52495e 1049e44421f17 175deb7d51ffc 1741099a784a0 1742f7af7940e 105534f2f323e 1fc264e2f735f'.split(' ');

/** Draws the code the way a camera sees it: turned, on a gray wall, with a quiet zone. */
function picture(width: number, height: number, side: number, degrees: number): Uint8ClampedArray {
  const bits = ROWS.map((row) => BigInt(`0x${row}`).toString(2).padStart(SIZE, '0'));
  const angle = (degrees * Math.PI) / 180;
  const pixels = new Uint8ClampedArray(width * height * 4);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const dx = x - width / 2;
      const dy = y - height / 2;
      const column = Math.floor(((dx * Math.cos(angle) + dy * Math.sin(angle)) / side + 0.5) * SIZE);
      const row = Math.floor(((dy * Math.cos(angle) - dx * Math.sin(angle)) / side + 0.5) * SIZE);
      const quiet = Math.min(column, row, SIZE - 1 - column, SIZE - 1 - row) >= -4;
      const value = bits[row]?.[column] === '1' ? 40 : quiet ? 235 : 130;
      pixels.fill(value, (y * width + x) * 4, (y * width + x) * 4 + 3);
      pixels[(y * width + x) * 4 + 3] = 255;
    }
  }
  return pixels;
}

describe('F44 QR decoder', () => {
  it.each([0, 12, 90, 180, 263])('reads the backend’s check-in code turned by %i degrees', (degrees) => {
    const text = decodeQr(picture(480, 400, 260, degrees), 480, 400);
    expect(parseCheckInLink(text ?? '')).toEqual({ shiftId: 7, token: '0123456789ABCDEF'.repeat(4) });
  });

  it('finds nothing in a picture without a code', () => {
    expect(decodeQr(new Uint8ClampedArray(320 * 240 * 4).fill(200), 320, 240)).toBeNull();
  });
});
