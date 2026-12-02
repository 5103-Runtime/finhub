import { Box, Button, Stack, TextField } from "@mui/material";
import { DialogBase } from "@app/components/Dialog/DialogBase";
import type { AdminUserResponse } from "@app/services/adminUsersApi";
import "@app/components/Form/Form.css";
import "./AdminUserDetailsDialog.css";

interface AdminUserDetailsDialogProps {
  user: AdminUserResponse | null;
  onClose: () => void;
}

interface UserDetailField {
  label: string;
  value: string;
  fullWidth?: boolean;
}

function formatDetailDate(value: string) {
  const date = new Date(value.includes("T") ? value : `${value}T00:00:00`);
  return Number.isNaN(date.getTime())
    ? "Not available"
    : date.toLocaleDateString(undefined, {
        year: "numeric",
        month: "long",
        day: "numeric",
      });
}

export default function AdminUserDetailsDialog({
  user,
  onClose,
}: AdminUserDetailsDialogProps) {
  const detailRows: UserDetailField[][] = user
    ? [
        [
          { label: "Email", value: user.email?.trim() ?? "" },
          {
            label: "Role",
            value: user.role === "administrator" ? "Administrator" : "User",
          },
        ],
        [
          { label: "First name", value: user.firstName?.trim() ?? "" },
          { label: "Last name", value: user.lastName?.trim() ?? "" },
        ],
        [
          { label: "Preferred name", value: user.preferredName?.trim() ?? "" },
          {
            label: "Date of birth",
            value: user.dateOfBirth ? formatDetailDate(user.dateOfBirth) : "",
          },
        ],
        [{ label: "User ID", value: user.id, fullWidth: true }],
        [
          { label: "Created", value: formatDetailDate(user.createdAt) },
          { label: "Last updated", value: formatDetailDate(user.updatedAt) },
        ],
      ]
    : [];

  return (
    <DialogBase
      open={Boolean(user)}
      title="User details"
      maxWidth="sm"
      onClose={onClose}
      actions={
        <Button className="dialog-cancel-button" onClick={onClose}>
          Close
        </Button>
      }
    >
      {user ? (
        <Box className="app-form admin-user-details-form">
          <Stack spacing={1.5}>
            {detailRows.map((row) => (
              <Box key={row[0].label} className="admin-user-details-row">
                {row.map(({ label, value, fullWidth }) => (
                  <TextField
                    key={label}
                    className={
                      fullWidth ? "admin-user-details-full-width" : undefined
                    }
                    label={value ? label : undefined}
                    placeholder={value ? undefined : label}
                    value={value}
                    fullWidth
                    slotProps={{
                      input: { readOnly: true },
                      htmlInput: { "aria-label": label },
                    }}
                  />
                ))}
              </Box>
            ))}
          </Stack>
        </Box>
      ) : null}
    </DialogBase>
  );
}
