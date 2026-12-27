// Frontend values from shared/domain.json.
import domain from '../../../shared/domain.json';

export const AUTH_COOKIE_NAME = domain.authCookieName;
export const MAIL_DELIVERY = domain.mailDelivery;
export const MEDIA_PREFIXES = {
  images: domain.imagesPrefix,
  thumbs: domain.thumbsPrefix,
  thumbnailRoots: domain.thumbnailFolders.map(folder => domain.imagesPrefix + folder),
} as const;
export const HOMEPAGE_PLACES = domain.homepagePlaces;
export const EVENT_TYPE_DEFS = domain.programmeTypes;
