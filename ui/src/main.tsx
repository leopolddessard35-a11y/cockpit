import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import "./styles/app.css";
import { App } from "./App";
import { FournisseurNotifications } from "./composants/Notifications";
import { creerPontDemo } from "./demo/pontDemo";
import { canalWebView, creerPontWebView2 } from "./pont/pontWebView2";

// Dans l'application Windows, WebView2 fournit le canal vers l'hôte .NET ;
// dans un navigateur (aperçu, développement), le pont de démonstration prend le relais.
const canal = canalWebView();
const pont = canal ? creerPontWebView2(canal) : creerPontDemo();

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <FournisseurNotifications>
      <App pont={pont} />
    </FournisseurNotifications>
  </StrictMode>,
);
