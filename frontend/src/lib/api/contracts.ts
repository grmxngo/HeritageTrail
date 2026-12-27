// Shapes of the JSON the backend API returns (see backend …/Models/Entities). The public site only reads these;
// it never writes a document directly — every change goes through an API endpoint.

/** One row of a site's timeline: a year and what happened then. */
interface TimelinePoint { year: string; text: string; }

/** A quotation shown beside a site's history, with the person or work it is attributed to. */
interface Epigraph { text: string; source: string; }

/** A heritage site or an associated heritage location. Field names match the API exactly (camelCase). */
export interface Site {
  id: string;
  name: string;
  slug: string;
  category: string;
  location: string;
  countryCode?: string | null;
  region?: string | null;
  historicalBackground: string;
  architectureSignificance: string;
  culturalBackground?: string;
  story?: string;
  /** Media-library paths in display order. The first image is the default cover. */
  images: string[];
  coverImage?: string;
  photoNotes?: { url: string; description: string; credit: string; source: string; focusX: number; focusY: number }[];
  facts: string[];
  video?: string;
  isAssociated: boolean;
  /** Position among the featured places of the homepage, when staff chose the site. */
  homePlace?: number | null;
  explainerVideo?: string;
  timeline: TimelinePoint[];
  quote?: Epigraph;
  guideName?: string;
  lat?: number;
  lon?: number;
}

// Only the fields a related card renders cross the wire.
export type SiteSummary = Pick<Site,
  'id' | 'slug' | 'name' | 'category' | 'isAssociated' | 'location' | 'images' | 'coverImage'>;

/** A programme (walk, cultural activity, exhibition or awareness talk). Dates are UTC ISO strings. */
export interface InterestStatus {
  interested: boolean;
  checkedIn?: boolean;
  /** Who will meet the group. Sent only to a member who takes part. */
  coordinator?: string | null;
  /** An admin, or the programme's own coordinator: they do not register. */
  staff?: boolean;
  /** Closed by the coordinator or an admin. */
  finished?: boolean;
  startDate?: string;
  registrationClosesAt?: string;
  remaining?: number;
  registrationClosed?: boolean;
  attendanceVersion?: number;
}

export interface EventItem {
  /** Closed by the coordinator or an admin. */
  finished?: boolean;
  /** Cancelled by an admin, for the reason below. */
  cancelled?: boolean;
  cancelReason?: string;
  id: string;
  title: string;
  slug: string;
  /** One of the four codes: walk | cultural | exhibition | awareness. */
  type: string;
  description: string;
  siteId?: string;
  site?: Pick<Site, 'name' | 'slug' | 'location'> & { images?: string[] };
  startDate: string;
  meetingDate?: string;
  registrationClosesAt: string;
  attendanceVersion: number;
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

export interface ContactInfo { mailConfigured?: boolean; id: string; address: string; phone: string; email: string; note: string; }

export interface CurrentUser { id: string; name: string; email: string; role: string; hasAvatar?: boolean; profileVersion?: number;
  /** Staff or members did something this person has not seen yet. */
  hasNews?: boolean; }

interface MemberQuery {
  id: string;
  subject: string;
  message: string;
  /** "Open" until the admin replies, then "Answered". */
  status: string;
  reply?: string | null;
  repliedAt?: string | null;
  createdAt: string;
}

interface AccountInvitation {
  id: string;
  toEmail: string;
  siteId: string;
  siteName?: string | null;
  siteSlug?: string | null;
  sentAt: string;
  /** SMTP acceptance or delivery failure. */
  status: string;
}

/** Everything the Account page shows, in one response. */
export interface AccountData {
  profile: {
    canChangeEmail?: boolean;
    emailVerified?: boolean;
    id: string;
    hasAvatar: boolean;
    profileVersion: number;
    name: string;
    email: string;
    createdAt: string;
    occupation?: string | null;
    organization?: string | null;
    phone?: string | null;
    address?: string | null;
  };
  checkedInEventIds: string[];
  /** What changed about a programme after the member registered, by programme id. */
  changes: Record<string, string>;
  /** Who will meet the group, by programme id. */
  coordinators: Record<string, string>;
  /** When the member last looked, and the ids of the programmes and queries that changed since. */
  seenAt: string;
  fresh: string[];
  /** An admin has removed the coordinator role since then. */
  coordinatorEnded?: boolean;
  events: EventItem[];
  queries: MemberQuery[];
  invitations: AccountInvitation[];
}

export interface RegisterBody {
  name: string;
  email: string;
  password: string;
  occupation: string;
}
