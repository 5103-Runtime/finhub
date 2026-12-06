import z from "zod";
import type {
  StatementMappingRequest,
  StatementMappingResponse,
} from "@app/services/statementMappingsApi";

/**
 * Splits text with one entry per line into trimmed, non-empty entries.
 */
export function parseList(text: string): string[] {
  return text
    .split(/\r?\n/)
    .map((entry) => entry.trim())
    .filter(Boolean);
}

function findDuplicate(entries: string[]): string | undefined {
  return entries.find((entry, index) => entries.indexOf(entry) !== index);
}

/**
 * Validates a statement mapping form. These checks mirror the API's catalog rules
 * so most problems are shown before the request is sent.
 * List fields are entered one entry per line.
 */
export const mappingSchema = z
  .object({
    bank: z
      .string()
      .trim()
      .min(1, "Bank is required.")
      .regex(
        /^[a-z0-9_]+$/,
        "Use lowercase letters, digits, or underscores only.",
      ),
    accountType: z.enum(["chequing", "savings", "credit_card"], {
      message: "Choose an account type.",
    }),
    match: z.string(),
    accountTypeColumn: z.string().trim(),
    accountTypeValues: z.string(),
    accountColumn: z.string().trim(),
    dateColumn: z.string().trim().min(1, "Date column is required."),
    dateFormat: z.string().trim().min(1, "Date format is required."),
    descriptionColumns: z.string(),
    amountColumn: z.string().trim().min(1, "Amount column is required."),
    invert: z.boolean(),
    balanceColumn: z.string().trim(),
    statusColumn: z.string().trim(),
    importStatuses: z.string(),
  })
  .superRefine((data, ctx) => {
    const add = (path: keyof typeof data, message: string) =>
      ctx.addIssue({ code: "custom", path: [path], message });

    const match = parseList(data.match);
    const description = parseList(data.descriptionColumns);
    const typeValues = parseList(data.accountTypeValues);
    const statuses = parseList(data.importStatuses);

    if (match.length === 0) {
      add("match", "Add at least one header cell, one per line.");
    } else if (findDuplicate(match)) {
      add("match", `"${findDuplicate(match)}" is listed more than once.`);
    }

    if (description.length === 0) {
      add("descriptionColumns", "Add at least one description column.");
    } else if (findDuplicate(description)) {
      add(
        "descriptionColumns",
        `"${findDuplicate(description)}" is listed more than once.`,
      );
    }

    if (findDuplicate(typeValues)) {
      add(
        "accountTypeValues",
        `"${findDuplicate(typeValues)}" is listed more than once.`,
      );
    }
    if (findDuplicate(statuses)) {
      add(
        "importStatuses",
        `"${findDuplicate(statuses)}" is listed more than once.`,
      );
    }

    if (data.accountTypeColumn && typeValues.length === 0) {
      add(
        "accountTypeValues",
        "Add values when an account type column is set.",
      );
    }
    if (!data.accountTypeColumn && typeValues.length > 0) {
      add("accountTypeColumn", "Set the column these values are read from.");
    }
    if (data.statusColumn && statuses.length === 0) {
      add("importStatuses", "Add statuses when a status column is set.");
    }
    if (!data.statusColumn && statuses.length > 0) {
      add("statusColumn", "Set the column these statuses are read from.");
    }

    if (match.length > 0) {
      const referenced: [keyof typeof data, string][] = [
        ["dateColumn", data.dateColumn],
        ["amountColumn", data.amountColumn],
        ["balanceColumn", data.balanceColumn],
        ["statusColumn", data.statusColumn],
        ["accountTypeColumn", data.accountTypeColumn],
        ["accountColumn", data.accountColumn],
      ];
      for (const [field, value] of referenced) {
        if (value && !match.includes(value)) {
          add(field, `"${value}" must also be in the match list.`);
        }
      }
      const missing = description.find((column) => !match.includes(column));
      if (missing) {
        add(
          "descriptionColumns",
          `"${missing}" must also be in the match list.`,
        );
      }
    }
  });

/**
 * The validated values of the mapping form.
 */
export type MappingFormData = z.infer<typeof mappingSchema>;

/**
 * The empty mapping form.
 */
export const emptyMappingForm: MappingFormData = {
  bank: "",
  accountType: "chequing",
  match: "",
  accountTypeColumn: "",
  accountTypeValues: "",
  accountColumn: "",
  dateColumn: "",
  dateFormat: "",
  descriptionColumns: "",
  amountColumn: "",
  invert: false,
  balanceColumn: "",
  statusColumn: "",
  importStatuses: "",
};

/**
 * Converts a stored mapping to form values.
 */
export function toMappingFormData(
  mapping: StatementMappingResponse,
): MappingFormData {
  return {
    bank: mapping.bank,
    accountType: mapping.accountType as MappingFormData["accountType"],
    match: mapping.match.join("\n"),
    accountTypeColumn: mapping.accountTypeColumn ?? "",
    accountTypeValues: (mapping.accountTypeValues ?? []).join("\n"),
    accountColumn: mapping.accountColumn ?? "",
    dateColumn: mapping.dateColumn,
    dateFormat: mapping.dateFormat,
    descriptionColumns: mapping.descriptionColumns.join("\n"),
    amountColumn: mapping.amountColumn,
    invert: mapping.invert,
    balanceColumn: mapping.balanceColumn ?? "",
    statusColumn: mapping.statusColumn ?? "",
    importStatuses: (mapping.importStatuses ?? []).join("\n"),
  };
}

/**
 * Converts validated form values to the API request.
 */
export function toMappingRequest(
  data: MappingFormData,
): StatementMappingRequest {
  const typeValues = parseList(data.accountTypeValues);
  const statuses = parseList(data.importStatuses);
  return {
    bank: data.bank,
    accountType: data.accountType,
    match: parseList(data.match),
    accountTypeColumn: data.accountTypeColumn || null,
    accountTypeValues: typeValues.length > 0 ? typeValues : null,
    accountColumn: data.accountColumn || null,
    dateColumn: data.dateColumn,
    dateFormat: data.dateFormat,
    descriptionColumns: parseList(data.descriptionColumns),
    amountColumn: data.amountColumn,
    invert: data.invert,
    balanceColumn: data.balanceColumn || null,
    statusColumn: data.statusColumn || null,
    importStatuses: statuses.length > 0 ? statuses : null,
  };
}
