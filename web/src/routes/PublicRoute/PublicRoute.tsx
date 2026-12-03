import { Navigate, Outlet } from "react-router-dom";
import { useEffect, useState } from "react";
import { getSession, type ApplicationRole } from "@app/services/authApi";

export default function PublicRoute() {
  const [isAuthenticated, setIsAuthenticated] = useState<boolean | null>(null);
  const [requiresProfileSetup, setRequiresProfileSetup] = useState(false);
  const [role, setRole] = useState<ApplicationRole | null>(null);

  useEffect(() => {
    getSession()
      .then((session) => {
        setRequiresProfileSetup(session.requiresProfileSetup);
        setRole(session.role);
        setIsAuthenticated(session.authenticated);
      })
      .catch(() => {
        setRole(null);
        setIsAuthenticated(false);
      });
  }, []);

  if (isAuthenticated === null) {
    return null;
  }

  if (isAuthenticated) {
    return (
      <Navigate
        to={
          requiresProfileSetup
            ? "/setup-profile"
            : role === "administrator"
              ? "/admin/users"
              : "/overview"
        }
        replace
      />
    );
  }

  return <Outlet />;
}
