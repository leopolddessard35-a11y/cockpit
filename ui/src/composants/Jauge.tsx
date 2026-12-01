/** Jauge de budget : au-delà de 100 %, elle passe en couleur de texte, jamais en rouge (rouge réservé à la santé). */
export function JaugeBudget({ pourcentage }: { pourcentage: number }) {
  return (
    <div className={`gauge${pourcentage > 100 ? " over" : ""}`} role="img" aria-label={`Budget consommé à ${pourcentage} %`}>
      <i style={{ width: `${Math.min(pourcentage, 100)}%` }} />
      <span className="lim" aria-hidden="true" />
    </div>
  );
}
