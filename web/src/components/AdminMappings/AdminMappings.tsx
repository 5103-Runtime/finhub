import { useEffect, useState } from "react";
import {
    Box,
    Button,
    Card,
    CardContent,
    Container,
    Stack,
    Typography,
} from "@mui/material";
import AddRounded from "@mui/icons-material/AddRounded";
import DeleteOutlineRounded from "@mui/icons-material/DeleteOutlineRounded";
import EditRounded from "@mui/icons-material/EditRounded";
import Footer from "@app/components/Footer";
import Navbar from "@app/components/Navbar";
import { ConfirmDialog } from "@app/components/Dialog";
import { PageAlert } from "@app/components/PageAlert/PageAlert";
import {
    deleteStatementMapping,
    getStatementMappings,
    type StatementMappingResponse,
} from "@app/services/statementMappingsApi";
import { accountTypeLabels } from "@app/utils/accounts";
import { getBankLabel } from "@app/utils/banks";
import { getErrorMessage } from "@app/utils/formErrors";
import type { AccountType } from "@app/services/accountsApi";
import MappingFormDialog from "./MappingFormDialog";
import "@app/components/Accounts/Accounts.css";
import "./AdminMappings.css";

const mappingKey = (mapping: StatementMappingResponse) =>
    `${mapping.bank}/${mapping.accountType}`;

const sortMappings = (items: StatementMappingResponse[]) =>
    [...items].sort((a, b) => mappingKey(a).localeCompare(mappingKey(b)));

export default function AdminMappings() {
    const [mappings, setMappings] = useState<StatementMappingResponse[]>([]);
    const [loading, setLoading] = useState(true);
    const [loadError, setLoadError] = useState("");
    const [actionError, setActionError] = useState("");
    const [successMessage, setSuccessMessage] = useState("");
    const [isFormOpen, setIsFormOpen] = useState(false);
    const [selected, setSelected] = useState<StatementMappingResponse | null>(
        null,
    );
    const [toDelete, setToDelete] = useState<StatementMappingResponse | null>(
        null,
    );
    const [isDeleteOpen, setIsDeleteOpen] = useState(false);
    const [deleting, setDeleting] = useState(false);

    useEffect(() => {
        let isCurrentRequest = true;
        getStatementMappings()
            .then((loaded) => {
                if (isCurrentRequest) {
                    setMappings(sortMappings(loaded));
                }
            })
            .catch((error) => {
                if (isCurrentRequest) {
                    setLoadError(getErrorMessage(error, "Unable to load mappings."));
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
    }, []);

    const openCreate = () => {
        setSelected(null);
        setIsFormOpen(true);
    };

    const openEdit = (mapping: StatementMappingResponse) => {
        setSelected(mapping);
        setIsFormOpen(true);
    };

    const handleSaved = (
        saved: StatementMappingResponse,
        previous: StatementMappingResponse | null,
    ) => {
        setMappings((current) =>
            sortMappings([
                ...current.filter(
                    (item) => !previous || mappingKey(item) !== mappingKey(previous),
                ),
                saved,
            ]),
        );
        setSuccessMessage(
            previous ? "Mapping updated successfully." : "Mapping added successfully.",
        );
    };

    const handleDelete = async () => {
        if (!toDelete) {
            return;
        }
        setDeleting(true);
        setActionError("");
        try {
            await deleteStatementMapping(toDelete.bank, toDelete.accountType);
            setMappings((current) =>
                current.filter((item) => mappingKey(item) !== mappingKey(toDelete)),
            );
            setSuccessMessage("Mapping deleted successfully.");
        } catch (error) {
            setActionError(getErrorMessage(error, "Unable to delete the mapping."));
        } finally {
            setDeleting(false);
            setIsDeleteOpen(false);
        }
    };

    return (
        <Box className="accounts-page">
            <Container maxWidth="xl" className="accounts-shell">
                <Navbar variant="admin" />
                <Box component="main">
                    <Box className="accounts-welcome">
                        <Box>
                            <Typography className="accounts-kicker">ADMINISTRATION</Typography>
                            <Typography component="h1" className="accounts-title">
                                Statement Mappings
                            </Typography>
                            {!loading && mappings.length > 0 && (
                                <Typography className="rules-summary">
                                    {mappings.length}{" "}
                                    {mappings.length === 1 ? "mapping" : "mappings"}
                                </Typography>
                            )}
                        </Box>
                        <Button
                            className="accounts-add-button"
                            startIcon={<AddRounded />}
                            onClick={openCreate}
                            disabled={loading}
                        >
                            Add mapping
                        </Button>
                    </Box>

                    {(loadError || actionError) && (
                        <PageAlert
                            severity="error"
                            onClose={() => {
                                setLoadError("");
                                setActionError("");
                            }}
                        >
                            {[loadError, actionError].filter(Boolean).join(" ")}
                        </PageAlert>
                    )}
                    {successMessage && (
                        <PageAlert severity="success" onClose={() => setSuccessMessage("")}>
                            {successMessage}
                        </PageAlert>
                    )}

                    {loading ? (
                        <Typography className="accounts-empty">
                            Loading mappings...
                        </Typography>
                    ) : loadError ? (
                        <Typography className="accounts-empty">
                            Mappings could not be loaded.
                        </Typography>
                    ) : mappings.length === 0 ? (
                        <Card className="rule-empty-card">
                            <CardContent>
                                <Typography component="h2" className="rule-empty-title">
                                    No mappings yet
                                </Typography>
                                <Typography className="rule-empty-copy">
                                    Statement uploads need at least one mapping to be parsed.
                                </Typography>
                                <Button
                                    className="accounts-add-button"
                                    startIcon={<AddRounded />}
                                    onClick={openCreate}
                                >
                                    Add your first mapping
                                </Button>
                            </CardContent>
                        </Card>
                    ) : (
                        <Stack spacing={1.5}>
                            {mappings.map((mapping) => (
                                <Card
                                    key={mappingKey(mapping)}
                                    className="mapping-card loaded-list-item"
                                >
                                    <CardContent>
                                        <Box className="mapping-body">
                                            <Typography className="mapping-title">
                                                {getBankLabel(mapping.bank)} ·{" "}
                                                {accountTypeLabels[mapping.accountType as AccountType] ??
                                                    mapping.accountType}
                                            </Typography>
                                            <Typography className="mapping-key">
                                                {mappingKey(mapping)}
                                            </Typography>
                                            <Box className="mapping-facts">
                                                <span>
                                                    Date: {mapping.dateColumn} ({mapping.dateFormat})
                                                </span>
                                                <span>Amount: {mapping.amountColumn}</span>
                                                <span>
                                                    Description: {mapping.descriptionColumns.join(" + ")}
                                                </span>
                                                {mapping.balanceColumn && (
                                                    <span>Balance: {mapping.balanceColumn}</span>
                                                )}
                                                {mapping.accountTypeColumn && (
                                                    <span>
                                                        {mapping.accountTypeColumn} ={" "}
                                                        {(mapping.accountTypeValues ?? []).join(", ")}
                                                    </span>
                                                )}
                                                {mapping.statusColumn && (
                                                    <span>
                                                        Imports {mapping.statusColumn} ={" "}
                                                        {(mapping.importStatuses ?? []).join(", ")}
                                                    </span>
                                                )}
                                                {mapping.invert && <span>Signs inverted</span>}
                                                <span>{mapping.match.length} header cells matched</span>
                                            </Box>
                                        </Box>
                                        <Box className="mapping-actions">
                                            <Button
                                                className="account-icon-button"
                                                aria-label={`Edit ${mappingKey(mapping)}`}
                                                onClick={() => openEdit(mapping)}
                                            >
                                                <EditRounded />
                                            </Button>
                                            <Button
                                                className="account-icon-button delete"
                                                aria-label={`Delete ${mappingKey(mapping)}`}
                                                onClick={() => {
                                                    setToDelete(mapping);
                                                    setActionError("");
                                                    setIsDeleteOpen(true);
                                                }}
                                            >
                                                <DeleteOutlineRounded />
                                            </Button>
                                        </Box>
                                    </CardContent>
                                </Card>
                            ))}
                        </Stack>
                    )}
                </Box>
                <Footer />
            </Container>

            <MappingFormDialog
                open={isFormOpen}
                mapping={selected}
                onClose={() => setIsFormOpen(false)}
                onSaved={handleSaved}
            />
            <ConfirmDialog
                open={isDeleteOpen}
                title="Delete mapping"
                message={
                    <>
                        Delete <strong>{toDelete ? mappingKey(toDelete) : ""}</strong>?
                        Statements in this format will no longer be recognized until a
                        mapping is added again.
                    </>
                }
                confirmLabel="Delete mapping"
                loading={deleting}
                onConfirm={handleDelete}
                onCancel={() => setIsDeleteOpen(false)}
                onExited={() => setToDelete(null)}
            />
        </Box>
    );
}