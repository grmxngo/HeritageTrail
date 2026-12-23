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
export interface ProgrammeProgress {
  registered: number;
  present?: number;
  minimum: number;
  capacity?: number | null;
  currentStep: number;
  finished: boolean;
}

export interface InterestStatus {
  interested: boolean;
  checkedIn?: boolean;
  progress?: ProgrammeProgress;
  photos?: (Pick<GalleryItem, 'id' | 'caption' | 'imageUrl'> & { step?: number | null })[];
  startDate?: string;
  registrationClosesAt?: string;
  registrationClosed?: boolean;
  attendanceVersion?: number;
}

export interface EventItem {
  progress?: ProgrammeProgress;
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

export interface ContactInfo { id: string; address: string; phone: string; email: string; note: string; }

export interface CurrentUser { id: string; name: string; email: string; role: string; hasAvatar?: boolean; profileVersion?: number; }

export interface MemberQuery {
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
  /** SMTP acceptance or delivery failure. */
  status: string;
}

/** Everything the Account page shows, in one response. */
export interface AccountData {
  profile: {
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
  events: EventItem[];
  queries: MemberQuery[];
  invitations: AccountInvitation[];
}

export interface RegisterBody {
  name: string;
  email: string;
  password: string;
  phone?: string;
  address?: string;
  occupation: string;
  organization?: string;
}
