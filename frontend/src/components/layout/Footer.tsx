// Site footer: the name, and the pages that are not in the menu.
import BrandMark from '@/components/brand/BrandMark';

export default function Footer() {
  return (
    <footer id="site-foot" className="site-foot">
      <div className="foot-in">
        <span className="wordmark"><BrandMark />HeritageTrail</span>
        <nav aria-label="Footer">
          <a href="/contact">Contact us</a>
          <a href="/privacy">Privacy</a>
          <a href="/terms">Terms</a>
        </nav>
      </div>
    </footer>
  );
}
