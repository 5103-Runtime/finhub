import { useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  Box,
  Button,
  Chip,
  Container,
  InputAdornment,
  Paper,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TableSortLabel,
  TextField,
  Typography,
} from "@mui/material";
import SearchRounded from "@mui/icons-material/SearchRounded";
import Footer from "@app/components/Footer";
import Navbar from "@app/components/Navbar";
import AdminUserDetailsDialog from "./AdminUserDetailsDialog";
import { PageAlert } from "@app/components/PageAlert/PageAlert";
import {
  getAdminUsers,
  type AdminUserResponse,
  type AdminUserSortField,
  type AdminUserSortOrder,
} from "@app/services/adminUsersApi";
import "./AdminUsers.css";

interface SortableColumn {
  label: string;
  field: AdminUserSortField;
}

const sortableColumns: SortableColumn[] = [
  { label: "User", field: "lastName" },
  { label: "Email", field: "email" },
  { label: "Role", field: "role" },
  { label: "Joined", field: "createdAt" },
  { label: "Last updated", field: "updatedAt" },
];

function getAdminUserSort(params: URLSearchParams): {
  sortBy: AdminUserSortField;
  sortOrder: AdminUserSortOrder;
} {
  const sortBy =
    sortableColumns.find((column) => column.field === params.get("sortBy"))
      ?.field ?? "createdAt";
  const sortOrder = params.get("sortOrder") === "asc" ? "asc" : "desc";

  return { sortBy, sortOrder };
}

function getUserName(user: AdminUserResponse) {
  const firstName = user.preferredName?.trim() || user.firstName?.trim() || "";
  const lastName = user.lastName?.trim() || "";
  return [firstName, lastName].filter(Boolean).join(" ") || "Unnamed user";
}

function formatDate(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? "—"
    : date.toLocaleDateString(undefined, {
        year: "numeric",
        month: "short",
        day: "numeric",
      });
}

export default function AdminUsers() {
  const [searchParams, setSearchParams] = useSearchParams();
  const { sortBy, sortOrder } = getAdminUserSort(searchParams);
  const [users, setUsers] = useState<AdminUserResponse[]>([]);
  const [accountEnabledById, setAccountEnabledById] = useState<
    Record<string, boolean>
  >({});
  const [selectedUser, setSelectedUser] = useState<AdminUserResponse | null>(
    null,
  );
  const [search, setSearch] = useState("");
  const [rowAnimationKey, setRowAnimationKey] = useState(0);
  const [loading, setLoading] = useState(true);
  const [hasLoadedUsers, setHasLoadedUsers] = useState(false);
  const [error, setError] = useState("");
  const [isLoadErrorDismissed, setIsLoadErrorDismissed] = useState(false);
  const [reloadToken, setReloadToken] = useState(0);
  const topScrollbarRef = useRef<HTMLDivElement>(null);
  const topScrollbarContentRef = useRef<HTMLDivElement>(null);
  const tableContainerRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const topScrollbar = topScrollbarRef.current;
    const topScrollbarContent = topScrollbarContentRef.current;
    const tableContainer = tableContainerRef.current;

    if (!topScrollbar || !topScrollbarContent || !tableContainer) {
      return;
    }

    const syncScroll = (source: HTMLElement, target: HTMLElement) => {
      if (target.scrollLeft !== source.scrollLeft) {
        target.scrollLeft = source.scrollLeft;
      }
    };
    const syncFromTop = () => syncScroll(topScrollbar, tableContainer);
    const syncFromTable = () => syncScroll(tableContainer, topScrollbar);
    const updateScrollbars = () => {
      const scrollWidth = tableContainer.scrollWidth;
      const hasOverflow = scrollWidth > tableContainer.clientWidth;

      topScrollbarContent.style.width = `${scrollWidth}px`;
      topScrollbar.classList.toggle("is-scrollable", hasOverflow);

      if (hasOverflow) {
        topScrollbar.scrollLeft = tableContainer.scrollLeft;
      } else {
        topScrollbar.scrollLeft = 0;
        tableContainer.scrollLeft = 0;
      }
    };

    topScrollbar.addEventListener("scroll", syncFromTop);
    tableContainer.addEventListener("scroll", syncFromTable);

    const resizeObserver = new ResizeObserver(updateScrollbars);
    resizeObserver.observe(tableContainer);
    const table = tableContainer.querySelector("table");
    if (table) {
      resizeObserver.observe(table);
    }

    updateScrollbars();

    return () => {
      topScrollbar.removeEventListener("scroll", syncFromTop);
      tableContainer.removeEventListener("scroll", syncFromTable);
      resizeObserver.disconnect();
    };
  }, [error, loading, users.length]);

  useEffect(() => {
    let isCurrentRequest = true;

    getAdminUsers(sortBy, sortOrder)
      .then((loadedUsers) => {
        if (isCurrentRequest) {
          setUsers(loadedUsers);
          setRowAnimationKey((key) => key + 1);
          setHasLoadedUsers(true);
        }
      })
      .catch((requestError: unknown) => {
        if (isCurrentRequest) {
          setIsLoadErrorDismissed(false);
          console.error(
            "Unable to load administrator user list:",
            requestError,
          );
          setError(
            requestError instanceof Error
              ? requestError.message
              : "Unable to load users.",
          );
        }
      })
      .finally(() => {
        if (isCurrentRequest) {
          setLoading(false);
        }
      });

    return () => {
      isCurrentRequest = false;
    };
  }, [reloadToken, sortBy, sortOrder]);

  const filteredUsers = useMemo(() => {
    const query = search.trim().toLocaleLowerCase();
    if (!query) {
      return users;
    }

    return users.filter((user) =>
      [getUserName(user), user.email ?? "", user.role, user.id].some((value) =>
        value.toLocaleLowerCase().includes(query),
      ),
    );
  }, [search, users]);

  const administratorCount = users.filter(
    (user) => user.role === "administrator",
  ).length;
  const userCount = users.filter((user) => user.role === "user").length;
  const filteredAdministratorCount = filteredUsers.filter(
    (user) => user.role === "administrator",
  ).length;
  const filteredUserCount = filteredUsers.filter(
    (user) => user.role === "user",
  ).length;

  const handleSort = (field: AdminUserSortField) => {
    const updatedParams = new URLSearchParams(searchParams);
    const nextSortOrder =
      sortBy === field && sortOrder === "asc" ? "desc" : "asc";

    updatedParams.set("sortBy", field);
    updatedParams.set("sortOrder", nextSortOrder);
    setError("");
    setSearchParams(updatedParams, { preventScrollReset: true });
  };

  return (
    <Box className="admin-users-page">
      <Container maxWidth="xl" className="admin-users-shell">
        <Navbar variant="admin" />

        <Box component="main">
          <Box className="admin-users-heading">
            <Box>
              <Typography className="admin-users-kicker">
                ADMINISTRATION
              </Typography>
              <Typography component="h1" className="admin-users-title">
                User Management
              </Typography>
            </Box>
          </Box>

          {error && !isLoadErrorDismissed ? (
            <PageAlert
              severity="error"
              onClose={() => setIsLoadErrorDismissed(true)}
              action={
                <Button
                  color="inherit"
                  size="small"
                  onClick={() => {
                    setLoading(!hasLoadedUsers);
                    setError("");
                    setIsLoadErrorDismissed(false);
                    setReloadToken((token) => token + 1);
                  }}
                >
                  Retry
                </Button>
              }
            >
              {error}
            </PageAlert>
          ) : null}

          <Paper className="admin-users-card" elevation={0}>
            <Box
              className="admin-users-toolbar"
              sx={{
                display: "flex",
                flexDirection: { xs: "column", lg: "row" },
                alignItems: { xs: "stretch", lg: "center" },
                justifyContent: "space-between",
                gap: 2,
              }}
            >
              <Box>
                <Typography
                  component="h2"
                  className="admin-users-section-title"
                >
                  All users
                </Typography>
                <Typography className="admin-users-result-count">
                  {search.trim() ? `${filteredUsers.length} of ` : ""}
                  {users.length} {users.length === 1 ? "account" : "accounts"}
                  {" · "}
                  {search.trim() ? `${filteredUserCount} of ` : ""}
                  {userCount} {userCount === 1 ? "user" : "users"}
                  {" · "}
                  {search.trim() ? `${filteredAdministratorCount} of ` : ""}
                  {administratorCount}{" "}
                  {administratorCount === 1 ? "admin" : "admins"}
                </Typography>
              </Box>
              <TextField
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                placeholder="Search name, email, or ID"
                aria-label="Search users"
                autoComplete="off"
                size="small"
                className="admin-users-search"
                slotProps={{
                  input: {
                    startAdornment: (
                      <InputAdornment position="start">
                        <SearchRounded />
                      </InputAdornment>
                    ),
                  },
                }}
              />
            </Box>

            <div
              ref={topScrollbarRef}
              className="admin-users-top-scrollbar"
              aria-hidden="true"
            >
              <div
                ref={topScrollbarContentRef}
                className="admin-users-top-scrollbar-content"
              />
            </div>

            <TableContainer
              ref={tableContainerRef}
              className="admin-users-table-container"
            >
              <Table aria-label="Users">
                <TableHead>
                  <TableRow>
                    {sortableColumns.map((column) => (
                      <TableCell
                        key={column.field}
                        className={
                          column.field === "role"
                            ? "admin-users-role-cell"
                            : undefined
                        }
                        sortDirection={
                          sortBy === column.field ? sortOrder : false
                        }
                      >
                        <TableSortLabel
                          active={sortBy === column.field}
                          direction={
                            sortBy === column.field ? sortOrder : "asc"
                          }
                          onClick={() => handleSort(column.field)}
                        >
                          {column.label}
                        </TableSortLabel>
                      </TableCell>
                    ))}
                    <TableCell className="admin-users-account-control-cell">
                      Account controls
                    </TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {loading ? (
                    <TableRow>
                      <TableCell colSpan={6} className="admin-users-message">
                        Loading users…
                      </TableCell>
                    </TableRow>
                  ) : error && !hasLoadedUsers ? (
                    <TableRow>
                      <TableCell colSpan={6} className="admin-users-message">
                        Users could not be loaded.
                      </TableCell>
                    </TableRow>
                  ) : filteredUsers.length === 0 ? (
                    <TableRow>
                      <TableCell colSpan={6} className="admin-users-message">
                        {search.trim()
                          ? "No users match your search."
                          : "No users found."}
                      </TableCell>
                    </TableRow>
                  ) : (
                    filteredUsers.map((user) => {
                      const isAccountEnabled =
                        accountEnabledById[user.id] ?? true;

                      return (
                        <TableRow
                          key={`${rowAnimationKey}-${user.id}`}
                          hover
                          className={`admin-users-data-row loaded-list-item${isAccountEnabled ? "" : " account-disabled"}`}
                          tabIndex={0}
                          aria-haspopup="dialog"
                          aria-label={`View details for ${getUserName(user)}`}
                          onClick={() => setSelectedUser(user)}
                          onKeyDown={(event) => {
                            if (event.key === "Enter" || event.key === " ") {
                              event.preventDefault();
                              setSelectedUser(user);
                            }
                          }}
                        >
                          <TableCell>
                            <Typography className="admin-users-name">
                              {getUserName(user)}
                            </Typography>
                          </TableCell>
                          <TableCell>{user.email ?? "—"}</TableCell>
                          <TableCell className="admin-users-role-cell">
                            <Chip
                              label={
                                user.role === "administrator"
                                  ? "Administrator"
                                  : "User"
                              }
                              className={
                                user.role === "administrator"
                                  ? "admin-users-role admin"
                                  : "admin-users-role"
                              }
                              size="small"
                            />
                          </TableCell>
                          <TableCell>{formatDate(user.createdAt)}</TableCell>
                          <TableCell>{formatDate(user.updatedAt)}</TableCell>
                          <TableCell
                            className="admin-users-account-control-cell"
                            onClick={(event) => event.stopPropagation()}
                            onKeyDown={(event) => event.stopPropagation()}
                          >
                            <Box className="admin-users-account-control">
                              <Typography
                                className="admin-users-account-status"
                                aria-hidden="true"
                              >
                                {isAccountEnabled ? "Enabled" : "Disabled"}
                              </Typography>
                              <Switch
                                checked={isAccountEnabled}
                                onChange={(_, checked) =>
                                  setAccountEnabledById((current) => ({
                                    ...current,
                                    [user.id]: checked,
                                  }))
                                }
                                size="small"
                                slotProps={{
                                  input: {
                                    "aria-label": `Account enabled status for ${getUserName(user)}`,
                                  },
                                }}
                              />
                            </Box>
                          </TableCell>
                        </TableRow>
                      );
                    })
                  )}
                </TableBody>
              </Table>
            </TableContainer>
          </Paper>
        </Box>

        <AdminUserDetailsDialog
          user={selectedUser}
          onClose={() => setSelectedUser(null)}
        />

        <Footer />
      </Container>
    </Box>
  );
}
