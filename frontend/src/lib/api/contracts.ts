// Shapes of the JSON the backend API returns (see backend …/Models/Entities). The public site only reads these;
// it never writes a document directly — every change goes through an API endpoint.

/** One row of a site's timeline: a year and what happened then. */
export interface TimelinePoint { year: string; text: string; }

/** A quotation shown beside a site's history, with the person or work it is attributed to. */
export interface Epigraph { text: string; source: string; }

/** A heritage site or an associated heritage location. Field names match the API exactly (camelCase). */
export interface Site {
  id: string;
  name: string;
  slug: string;
  category: string;
  location: string;
  historicalBackground: string;
  architectureSignificance: string;
  culturalBackground?: string;
  story?: string;
  /** Media-library paths in display order. The first image is the default cover. */
  images: string[];
  facts: string[];
  video?: string;
  isAssociated: boolean;
  explainerVideo?: string;
  timeline: TimelinePoint[];
  quote?: Epigraph;
  guideName?: string;
  lat?: number;
  lon?: number;
}

/** A programme (walk, cultural activity, exhibition or awareness talk). Dates are UTC ISO strings. */
export interface EventItem {
  id: string;
  title: string;
  slug: string;
  /** One of the four codes: walk | cultural | exhibition | awareness. */
  type: string;
  description: string;
  siteId?: string;
  site?: Pick<Site, 'name' | 'slug' | 'location'>;
  startDate: string;
  endDate: string;
  /** IANA id of the venue's zone, used to print the venue's local time. */
  timeZone?: string;
  venue: string;
  itinerary: string[];
  guideName?: string;
  posterUrl?: string;
}

export interface AboutPage {
  id: string;
  slug: string;
  title: string;
  /** One paragraph per line. */
  content: string;
  heroImage?: string;
}

export interface Category { id: string; name: string; }

export interface GalleryItem {
  id: string;
  caption: string;
  imageUrl: string;
  refType?: string;
  refId?: string | null;
  refUrl?: string | null;
  refTitle?: string | null;
}

export interface ContactInfo { id: string; address: string; phone: string; email: string; note: string; }

export interface CurrentUser { id: string; name: string; email: string; role: string; }

export interface AccountQuery {
  id: string;
  subject: string;
  message: string;
  /** "Open" until the admin replies, then "Answered". */
  status: string;
  reply?: string | null;
  createdAt: string;
}

export interface AccountInvitation {
  id: string;
  toEmail: string;
  siteId: string;
  siteName?: string | null;
  siteSlug?: string | null;
  sentAt: string;
  /** "saved-to-outbox" or "accepted-by-mail-server": what the mail sender reported. */
  status: string;
}

/** Everything the Account page shows, in one response. */
export interface AccountData { events: EventItem[]; queries: AccountQuery[]; invitations: AccountInvitation[]; }

export interface RegisterBody {
  name: string;
  email: string;
  password: string;
  phone?: string;
  address?: string;
  occupation: string;
  organization?: string;
}
