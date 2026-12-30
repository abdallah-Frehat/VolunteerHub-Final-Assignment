/**
 * F56: writes one worksheet as a real .xlsx file without adding a dependency.
 * An .xlsx file is a ZIP of XML parts; the parts are stored uncompressed.
 */
export type XlsxCell = string | number;

export const XLSX_MIME = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';

const XML = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>';
const MAIN = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main';
const RELS = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
const PACKAGE = 'http://schemas.openxmlformats.org/package/2006';

export function buildXlsx(sheetName: string, rows: readonly (readonly XlsxCell[])[]): Blob {
  const type = 'application/vnd.openxmlformats-officedocument.spreadsheetml';
  return new Blob(
    [
      zip([
        [
          '[Content_Types].xml',
          `${XML}<Types xmlns="${PACKAGE}/content-types">` +
            '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>' +
            `<Override PartName="/xl/workbook.xml" ContentType="${type}.sheet.main+xml"/>` +
            `<Override PartName="/xl/worksheets/sheet1.xml" ContentType="${type}.worksheet+xml"/></Types>`,
        ],
        [
          '_rels/.rels',
          `${XML}<Relationships xmlns="${PACKAGE}/relationships">` +
            `<Relationship Id="rId1" Type="${RELS}/officeDocument" Target="xl/workbook.xml"/></Relationships>`,
        ],
        [
          'xl/workbook.xml',
          `${XML}<workbook xmlns="${MAIN}" xmlns:r="${RELS}"><sheets>` +
            `<sheet name="${escapeXml(sheetName)}" sheetId="1" r:id="rId1"/></sheets></workbook>`,
        ],
        [
          'xl/_rels/workbook.xml.rels',
          `${XML}<Relationships xmlns="${PACKAGE}/relationships">` +
            `<Relationship Id="rId1" Type="${RELS}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>`,
        ],
        [
          'xl/worksheets/sheet1.xml',
          `${XML}<worksheet xmlns="${MAIN}"><cols><col min="1" max="6" width="24" customWidth="1"/></cols>` +
            `<sheetData>${rows.map(rowXml).join('')}</sheetData></worksheet>`,
        ],
      ]),
    ],
    { type: XLSX_MIME },
  );
}

function rowXml(cells: readonly XlsxCell[]): string {
  // Text is always an inline string, so a name such as "=1+1" is never read as a formula.
  const xml = cells.map((cell) =>
    typeof cell === 'number'
      ? `<c><v>${cell}</v></c>`
      : `<c t="inlineStr"><is><t xml:space="preserve">${escapeXml(cell)}</t></is></c>`,
  );
  return `<row>${xml.join('')}</row>`;
}

function escapeXml(value: string): string {
  return (
    value
      // XML 1.0 does not allow these control characters at all.
      // eslint-disable-next-line no-control-regex
      .replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F]/g, '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
  );
}

function zip(
  files: readonly (readonly [name: string, content: string])[],
): Uint8Array<ArrayBuffer> {
  const encoder = new TextEncoder();
  const entries = files.map(([name, content]) => {
    const data = encoder.encode(content);
    return { name: encoder.encode(name), data, crc: crc32(data) };
  });
  const size = entries.reduce(
    (sum, { name, data }) => sum + 76 + name.length * 2 + data.length,
    22,
  );
  const bytes = new Uint8Array(size);
  const view = new DataView(bytes.buffer);
  let at = 0;
  const u16 = (...values: number[]) =>
    values.forEach((value) => (view.setUint16(at, value, true), (at += 2)));
  const u32 = (...values: number[]) =>
    values.forEach((value) => (view.setUint32(at, value, true), (at += 4)));
  const put = (data: Uint8Array) => (bytes.set(data, at), (at += data.length));
  /** Version 2.0, UTF-8 names, stored, 1980-01-01 00:00. */
  const common = ({ name, data, crc }: (typeof entries)[number]) => {
    u16(20, 0x0800, 0, 0, 0x21);
    u32(crc, data.length, data.length);
    u16(name.length, 0);
  };

  const offsets = entries.map((entry) => {
    const offset = at;
    u32(0x04034b50);
    common(entry);
    put(entry.name);
    put(entry.data);
    return offset;
  });
  const directory = at;
  entries.forEach((entry, index) => {
    u32(0x02014b50);
    u16(20);
    common(entry);
    u16(0, 0, 0);
    u32(0, offsets[index]);
    put(entry.name);
  });
  const directorySize = at - directory;
  u32(0x06054b50);
  u16(0, 0, entries.length, entries.length);
  u32(directorySize, directory);
  u16(0);
  return bytes;
}

function crc32(data: Uint8Array): number {
  let crc = 0xffffffff;
  for (const byte of data) {
    crc ^= byte;
    for (let bit = 0; bit < 8; bit++) crc = (crc >>> 1) ^ (crc & 1 ? 0xedb88320 : 0);
  }
  return (crc ^ 0xffffffff) >>> 0;
}
