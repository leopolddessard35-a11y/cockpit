/**
 * Logo Cockpit : carré arrondi bleu d'action et cadran de tableau de bord.
 * Même dessin que assets/logo/cockpit.svg (source de l'icône Windows cockpit.ico).
 */
export function Logo({ taille = 24 }: { taille?: number }) {
  return (
    <svg className="brand-mark" width={taille} height={taille} viewBox="0 0 256 256" aria-hidden="true" focusable="false">
      <defs>
        <linearGradient id="logo-fond" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#3d9bff" />
          <stop offset="1" stopColor="#0058bd" />
        </linearGradient>
        <linearGradient id="logo-reflet" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#ffffff" stopOpacity=".28" />
          <stop offset=".55" stopColor="#ffffff" stopOpacity="0" />
        </linearGradient>
      </defs>
      <rect x="8" y="8" width="240" height="240" rx="58" fill="url(#logo-fond)" />
      <rect x="8" y="8" width="240" height="240" rx="58" fill="url(#logo-reflet)" />
      <path d="M 80.2 182.8 A 66 66 0 1 1 175.8 182.8" fill="none" stroke="#ffffff" strokeWidth="22" strokeLinecap="round" />
      <path d="M 128 138 L 164 96" fill="none" stroke="#ffffff" strokeWidth="20" strokeLinecap="round" />
      <circle cx="128" cy="138" r="15" fill="#ffffff" />
    </svg>
  );
}
