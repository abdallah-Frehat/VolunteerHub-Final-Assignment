import { decodeQr } from './qr-decoder';

/** Why the camera cannot be used, in words a volunteer can act on. */
export type CameraProblem = 'denied' | 'missing' | 'busy' | 'unsupported';

interface NativeDetector {
  detect(source: HTMLVideoElement): Promise<{ rawValue: string }[]>;
}
type NativeDetectorClass = {
  new (options: { formats: string[] }): NativeDetector;
  getSupportedFormats(): Promise<string[]>;
};

const LOOK_EVERY_MS = 120;
const LONGEST_SIDE = 800;

export function cameraProblem(error: unknown): CameraProblem {
  const name = error instanceof DOMException ? error.name : '';
  if (name === 'NotAllowedError' || name === 'SecurityError') return 'denied';
  if (name === 'NotFoundError' || name === 'OverconstrainedError') return 'missing';
  if (name === 'NotReadableError' || name === 'AbortError') return 'busy';
  return 'unsupported';
}

/** Opens the back camera. Browsers only allow it on HTTPS and on localhost. */
export async function openCamera(): Promise<MediaStream> {
  if (!navigator.mediaDevices?.getUserMedia) throw new Error('No camera support');
  return navigator.mediaDevices.getUserMedia({
    audio: false,
    video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 960 } },
  });
}

/**
 * Reads QR codes from a playing video until `found` returns true. Uses the browser's own detector
 * where there is one, and ours everywhere else. Returns the function that stops it.
 */
export function watchForQr(video: HTMLVideoElement, found: (text: string) => boolean): () => void {
  const canvas = document.createElement('canvas');
  const context = canvas.getContext('2d', { willReadFrequently: true });
  let stopped = false;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const readFrame = (): string | null => {
    const scale = Math.min(1, LONGEST_SIDE / Math.max(video.videoWidth, video.videoHeight));
    const width = Math.round(video.videoWidth * scale);
    const height = Math.round(video.videoHeight * scale);
    if (!context || !width || !height) return null;
    canvas.width = width;
    canvas.height = height;
    context.drawImage(video, 0, 0, width, height);
    return decodeQr(context.getImageData(0, 0, width, height).data, width, height);
  };

  void nativeDetector().then((native) => {
    const look = async () => {
      if (stopped) return;
      const text =
        (await native?.detect(video).then((codes) => codes[0]?.rawValue ?? null, () => null)) ?? readFrame();
      if (stopped || (text && found(text))) return;
      timer = setTimeout(look, LOOK_EVERY_MS);
    };
    void look();
  });

  return () => {
    stopped = true;
    clearTimeout(timer);
  };
}

async function nativeDetector(): Promise<NativeDetector | null> {
  const Detector = (globalThis as { BarcodeDetector?: NativeDetectorClass }).BarcodeDetector;
  try {
    return Detector && (await Detector.getSupportedFormats()).includes('qr_code')
      ? new Detector({ formats: ['qr_code'] })
      : null;
  } catch {
    return null;
  }
}
