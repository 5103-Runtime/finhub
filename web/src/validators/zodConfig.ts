import z from "zod";

/**
 * Zod checks whether it may build validators with `new Function`. The site's content
 * security policy blocks that and logs the attempt on every page load, so the check is turned off.
 */
z.config({ jitless: true });
