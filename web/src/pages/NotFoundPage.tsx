import { useNavigate } from "react-router-dom";

import { EmptyState } from "../components/EmptyState";
import { content } from "../content";

/** Catch-all route: unknown addresses render inside the shell. */
export function NotFoundPage() {
  const navigate = useNavigate();

  return (
    <EmptyState
      title={content.notFound.title}
      description={content.notFound.description}
      action={{ label: content.notFound.actionLabel, onClick: () => navigate("/") }}
    />
  );
}
