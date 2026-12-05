import { useState } from "react";
import { Alert, Box, IconButton, Snackbar } from "@mui/material";
import CloseRounded from "@mui/icons-material/CloseRounded";
import type { ReactNode, SyntheticEvent } from "react";
import { useToastTopOffset } from "@app/hooks/useToastTopOffset";
import "./PageAlert.css";

type PageAlertProps = {
  severity: "error" | "success";
  children: ReactNode;
  onClose?: () => void;
  action?: ReactNode;
};

export function PageAlert({
  severity,
  children,
  onClose,
  action,
}: PageAlertProps) {
  const [dismissedMessage, setDismissedMessage] = useState<ReactNode | null>(
    null,
  );
  const toastTop = useToastTopOffset();

  const handleManualClose = () => {
    setDismissedMessage(children);
    onClose?.();
  };

  const handleSnackbarClose = (
    _event: SyntheticEvent | Event,
    reason?: string,
  ) => {
    if (reason !== "clickaway") {
      setDismissedMessage(children);
    }
  };

  const alertAction = (
    <Box className="page-alert-actions">
      {action}
      <IconButton
        color="inherit"
        size="small"
        aria-label={`Dismiss ${severity} message`}
        onClick={handleManualClose}
      >
        <CloseRounded fontSize="small" />
      </IconButton>
    </Box>
  );

  return (
    <Snackbar
      open={dismissedMessage !== children}
      autoHideDuration={severity === "success" ? 6000 : null}
      onClose={handleSnackbarClose}
      anchorOrigin={{ vertical: "top", horizontal: "right" }}
      className="page-alert-toast"
      style={{ top: `${toastTop}px` }}
    >
      <Alert
        className={`page-alert page-alert-${severity}`}
        severity={severity}
        variant="outlined"
        role={severity === "error" ? "alert" : "status"}
        action={alertAction}
      >
        {children}
      </Alert>
    </Snackbar>
  );
}
