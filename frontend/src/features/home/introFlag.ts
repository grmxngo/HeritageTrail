// Shared between the root layout (which runs the script before the first paint) and the Intro component.

/** Class the script puts on <html> for the first visit of a session on the home page. */
export const INTRO_CLASS = 'ht-intro';

/**
 * Runs before the first paint of every page (see app/layout.tsx). On the home page, for a visitor who has not
 * seen the intro in this session and does not prefer reduced motion, it marks <html> with the intro class.
 * While the class is present the stylesheet hides the page behind a limestone cover, so the hero never flashes
 * before the intro component has loaded. The safety timeout removes the class whatever happens.
 */
export const INTRO_FLAG_SCRIPT = `(function(){try{if(location.pathname!=="/"||matchMedia("(prefers-reduced-motion: reduce)").matches||sessionStorage.getItem("ht-intro"))return;sessionStorage.setItem("ht-intro","1");var r=document.documentElement;r.classList.add("${INTRO_CLASS}");setTimeout(function(){if(!r.classList.contains("${INTRO_CLASS}-stage"))r.classList.remove("${INTRO_CLASS}")},2600)}catch(e){}})();`;
