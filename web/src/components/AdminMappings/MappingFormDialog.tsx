import { useEffect, useState } from "react";
import { Box, Checkbox, FormControlLabel, Typography } from "@mui/material";
import {
    Controller,
    useForm,
    type SubmitHandler,
    type UseFormSetError,
} from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { FormDialog } from "@app/components/Dialog";
import { SelectFormField, TextFormField } from "@app/components/Form";
import { ApiError } from "@app/services/apiClient";
import {
    createStatementMapping,
    updateStatementMapping,
    type StatementMappingResponse,
} from "@app/services/statementMappingsApi";
import { accountTypeLabels } from "@app/utils/accounts";
import { getErrorMessage } from "@app/utils/formErrors";
import {
    emptyMappingForm,
    mappingSchema,
    toMappingFormData,
    toMappingRequest,
    type MappingFormData,
} from "@app/validators/mappingSchemas";

type MappingFormDialogProps = {
    open: boolean;
    mapping: StatementMappingResponse | null;
    onClose: () => void;
    onSaved: (
        saved: StatementMappingResponse,
        previous: StatementMappingResponse | null,
    ) => void;
};

const accountTypeOptions = Object.entries(accountTypeLabels).map(
    ([value, label]) => ({ value, label }),
);

const formFields = Object.keys(emptyMappingForm);

function applyServerFieldErrors(
    err: unknown,
    setError: UseFormSetError<MappingFormData>,
) {
    if (!(err instanceof ApiError) || !err.fieldErrors) {
        return;
    }
    for (const [key, messages] of Object.entries(err.fieldErrors)) {
        const field = key.charAt(0).toLowerCase() + key.slice(1);
        if (formFields.includes(field) && messages[0]) {
            setError(field as keyof MappingFormData, {
                type: "server",
                message: messages[0],
            });
        }
    }
}

export default function MappingFormDialog({
    open,
    mapping,
    onClose,
    onSaved,
}: MappingFormDialogProps) {
    const [serverError, setServerError] = useState("");
    const form = useForm<MappingFormData>({
        resolver: zodResolver(mappingSchema),
        defaultValues: emptyMappingForm,
        mode: "onTouched",
    });

    useEffect(() => {
        if (open) {
            form.reset(mapping ? toMappingFormData(mapping) : emptyMappingForm);
        }
    }, [open, mapping, form]);

    const handleClose = () => {
        setServerError("");
        onClose();
    };

    const onSubmit: SubmitHandler<MappingFormData> = async (data) => {
        setServerError("");
        const request = toMappingRequest(data);
        try {
            const saved = mapping
                ? await updateStatementMapping(
                    mapping.bank,
                    mapping.accountType,
                    request,
                )
                : await createStatementMapping(request);
            onSaved(saved, mapping);
            onClose();
        } catch (error) {
            applyServerFieldErrors(error, form.setError);
            setServerError(getErrorMessage(error, "Unable to save the mapping."));
        }
    };

    return (
        <FormDialog
            open={open}
            title={mapping ? "Edit mapping" : "Add a mapping"}
            form={form}
            onSubmit={onSubmit}
            onClose={handleClose}
            submitLabel={mapping ? "Save mapping" : "Add mapping"}
            error={serverError}
        >
            <Box className="mapping-dialog-form">
                <Typography className="mapping-dialog-section-label">BANK</Typography>
                <Box className="mapping-dialog-grid">
                    <TextFormField<MappingFormData>
                        name="bank"
                        label="Bank key"
                        required
                        helperText="Lowercase, e.g. rbc"
                    />
                    <SelectFormField<MappingFormData>
                        name="accountType"
                        label="Account type"
                        options={accountTypeOptions}
                        required
                    />
                </Box>

                <Typography className="mapping-dialog-section-label">
                    FILE DETECTION
                </Typography>
                <TextFormField<MappingFormData>
                    name="match"
                    label="Header cells that must be present"
                    required
                    multiline
                    minRows={3}
                    fullWidth
                    helperText="One per line. Every column used below must be listed here."
                />
                <Box className="mapping-dialog-grid">
                    <TextFormField<MappingFormData>
                        name="accountTypeColumn"
                        label="Account type column"
                        helperText="Optional"
                    />
                    <TextFormField<MappingFormData>
                        name="accountTypeValues"
                        label="Account type values"
                        multiline
                        minRows={2}
                        helperText="One per line. Required if account type column exists."
                    />
                </Box>

                <Typography className="mapping-dialog-section-label">
                    TRANSACTION COLUMNS
                </Typography>
                <Box className="mapping-dialog-grid">
                    <TextFormField<MappingFormData>
                        name="dateColumn"
                        label="Date column"
                        required
                    />
                    <TextFormField<MappingFormData>
                        name="dateFormat"
                        label="Date format"
                        required
                        helperText="e.g. M/d/yyyy"
                    />
                    <TextFormField<MappingFormData>
                        name="amountColumn"
                        label="Amount column"
                        required
                    />
                    <TextFormField<MappingFormData>
                        name="balanceColumn"
                        label="Balance column"
                        helperText="Optional"
                    />
                    <TextFormField<MappingFormData>
                        name="accountColumn"
                        label="Account number column"
                        helperText="Optional. Every row must match."
                    />
                </Box>
                <TextFormField<MappingFormData>
                    name="descriptionColumns"
                    label="Description columns"
                    required
                    multiline
                    minRows={2}
                    fullWidth
                    helperText="One per line, joined in order."
                />
                <Controller
                    name="invert"
                    control={form.control}
                    render={({ field }) => (
                        <FormControlLabel
                            className="mapping-dialog-checkbox"
                            control={
                                <Checkbox
                                    checked={field.value}
                                    onChange={(event) => field.onChange(event.target.checked)}
                                />
                            }
                            label="Invert amount signs (export lists charges as positive)"
                        />
                    )}
                />

                <Typography className="mapping-dialog-section-label">
                    ROW STATUS
                </Typography>
                <Box className="mapping-dialog-grid">
                    <TextFormField<MappingFormData>
                        name="statusColumn"
                        label="Status column"
                        helperText="Optional"
                    />
                    <TextFormField<MappingFormData>
                        name="importStatuses"
                        label="Statuses to import"
                        multiline
                        minRows={2}
                        helperText="One per line. Other statuses are skipped."
                    />
                </Box>
            </Box>
        </FormDialog>
    );
}