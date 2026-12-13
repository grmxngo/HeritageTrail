// Shared domain vocabulary, role/status constants and media prefixes from shared/contracts/domain.json.
import domain from '../../../shared/contracts/domain.json';

export const AUTH_COOKIE_NAME = domain.authCookieName;
export const USER_ROLES = domain.roles;
export const QUERY_STATUSES = domain.queryStatuses;
export const MAIL_DELIVERY = domain.mailDelivery;
export const MEDIA_PREFIXES = {
  images: domain.imagesPrefix,
  thumbs: domain.thumbsPrefix,
} as const;
export const PROGRAMME_TYPE_DEFS = domain.programmeTypes;
