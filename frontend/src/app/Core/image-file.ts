/** ProfilePhotoUploadDtoValidator, used by the API for photos and event covers. */
const IMAGE_NAME = /\.(jpe?g|png|gif|webp)$/i;
const IMAGE_BYTES = 2 * 1024 * 1024;

export const IMAGE_ACCEPT = '.jpg,.jpeg,.png,.gif,.webp';

/** Why the API would refuse this image, or an empty text when it would not. */
export function imageFileError(file: File): string {
  if (!IMAGE_NAME.test(file.name)) return 'Choose a JPG, PNG, GIF or WebP image.';
  if (file.size === 0 || file.size > IMAGE_BYTES) return 'Choose an image of up to 2 MB.';
  return '';
}
