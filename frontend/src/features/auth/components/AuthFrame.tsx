import Stage from '@/components/stage/Stage';
import { siteKey } from '@/features/sites/lib/stage-photos';

const slug = 'hue-imperial-city';
const photos = { [siteKey(slug)]: { src: `/images/sites/${slug}/img0.jpg`, alt: '' } };

// Every account form stands beside the same photograph, in the frame that the other pages use.
export default function AuthFrame({ children }: { children: React.ReactNode }) {
  return <Stage photos={photos} open form>{children}</Stage>;
}
