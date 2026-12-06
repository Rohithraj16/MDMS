import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import { useSearchParams } from "react-router-dom";
import "./DataTable.css";
import "./ServerDataTable.css";

export interface ServerDataTableColumn<T extends object> {
  key: keyof T;
  header: string;
  sortBy?: string;
  render?: (row: T) => ReactNode;
}

export interface ServerDataTableFilter {
  param: string;
  label: string;
  options: Array<{ value: string; label: string }>;
  multiple?: boolean;
}

export type ServerDataTableFilterValue = string | string[];

export interface ServerDataTableQuery {
  page: number;
  pageSize: number;
  search: string;
  sortBy?: string;
  sortDir: "asc" | "desc";
  filters: Readonly<Record<string, ServerDataTableFilterValue>>;
}

export interface ServerDataTableAction<T extends object> {
  label: string;
  canRun: (row: T) => boolean;
  onSelect: (row: T) => void;
}

interface ServerDataTableProps<T extends object> {
  data: T[];
  columns: ServerDataTableColumn<T>[];
  getRowKey: (row: T) => string | number;
  totalCount: number;
  onQueryChange: (query: ServerDataTableQuery) => void;
  defaultPageSize?: number;
  pageSizeOptions?: number[];
  defaultSortBy?: string;
  defaultSortDir?: "asc" | "desc";
  searchPlaceholder?: string;
  searchLabel?: string;
  searchDebounceMs?: number;
  filters?: ServerDataTableFilter[];
  queryParamPrefix?: string;
  actions?: ServerDataTableAction<T>[];
  isLoading?: boolean;
  error?: ReactNode;
  onRetry?: () => void;
  emptyState?: ReactNode;
}

const DEFAULT_PAGE_SIZE_OPTIONS = [10, 25, 50, 100];
const EMPTY_FILTERS: ServerDataTableFilter[] = [];

interface DebouncedSearchInputProps {
  value: string;
  label: string;
  placeholder: string;
  debounceMs: number;
  onCommit: (value: string) => void;
}

function DebouncedSearchInput({
  value,
  label,
  placeholder,
  debounceMs,
  onCommit,
}: DebouncedSearchInputProps) {
  const [draft, setDraft] = useState(value);

  useEffect(() => {
    const nextSearch = draft.trim();
    if (nextSearch === value) return;

    const timeout = window.setTimeout(
      () => onCommit(nextSearch),
      debounceMs,
    );
    return () => window.clearTimeout(timeout);
  }, [debounceMs, draft, onCommit, value]);

  return (
    <label className="server-data-table__search">
      <span className="visually-hidden">{label}</span>
      <input
        type="search"
        aria-label={label}
        placeholder={placeholder}
        value={draft}
        onChange={(event) => setDraft(event.target.value)}
      />
    </label>
  );
}

function positiveInteger(value: string | null, fallback: number): number {
  if (!value || !/^\d+$/.test(value)) return fallback;
  const parsed = Number(value);
  return Number.isSafeInteger(parsed) && parsed > 0 ? parsed : fallback;
}

export default function ServerDataTable<T extends object>({
  data,
  columns,
  getRowKey,
  totalCount,
  onQueryChange,
  defaultPageSize = 10,
  pageSizeOptions = DEFAULT_PAGE_SIZE_OPTIONS,
  defaultSortBy,
  defaultSortDir = "asc",
  searchPlaceholder = "Search...",
  searchLabel = "Search table",
  searchDebounceMs = 300,
  filters = EMPTY_FILTERS,
  queryParamPrefix = "",
  actions = [],
  isLoading = false,
  error,
  onRetry,
  emptyState = "No records found.",
}: ServerDataTableProps<T>) {
  const [searchParams, setSearchParams] = useSearchParams();
  const paramsKey = searchParams.toString();
  const filterSignature = JSON.stringify(
    filters.map(({ param, multiple }) => [param, Boolean(multiple)]),
  );
  const filterDefinitions = useMemo(
    () =>
      (
        JSON.parse(filterSignature) as Array<[string, boolean]>
      ).map(([param, multiple]) => ({ param, multiple })),
    [filterSignature],
  );
  const keyFor = useCallback(
    (name: string) => (queryParamPrefix ? `${queryParamPrefix}.${name}` : name),
    [queryParamPrefix],
  );
  const params = useMemo(() => new URLSearchParams(paramsKey), [paramsKey]);

  const query = useMemo<ServerDataTableQuery>(() => {
    const filterValues: Record<string, ServerDataTableFilterValue> = {};
    for (const filter of filterDefinitions) {
      const values = params.getAll(keyFor(filter.param));
      filterValues[filter.param] = filter.multiple
        ? values
        : values[0] ?? "";
    }

    const requestedSortDir = params.get(keyFor("sortDir"));
    return {
      page: positiveInteger(params.get(keyFor("page")), 1),
      pageSize: positiveInteger(
        params.get(keyFor("pageSize")),
        defaultPageSize,
      ),
      search: params.get(keyFor("search")) ?? "",
      sortBy: params.get(keyFor("sortBy")) ?? defaultSortBy,
      sortDir:
        requestedSortDir === "asc" || requestedSortDir === "desc"
          ? requestedSortDir
          : defaultSortDir,
      filters: filterValues,
    };
  }, [
    defaultPageSize,
    defaultSortBy,
    defaultSortDir,
    filterDefinitions,
    keyFor,
    params,
  ]);

  const onQueryChangeRef = useRef(onQueryChange);
  useEffect(() => {
    onQueryChangeRef.current = onQueryChange;
  }, [onQueryChange]);
  useEffect(() => {
    onQueryChangeRef.current(query);
  }, [query]);

  const updateUrl = useCallback(
    (updates: {
      page?: number;
      pageSize?: number;
      search?: string;
      sortBy?: string;
      sortDir?: "asc" | "desc";
      filter?: { param: string; value: ServerDataTableFilterValue };
    }) => {
      setSearchParams(
        (current) => {
          const next = new URLSearchParams(current);
          const setOrDelete = (name: string, value: string | undefined) => {
            const key = keyFor(name);
            if (value) next.set(key, value);
            else next.delete(key);
          };

          if (updates.page !== undefined) {
            setOrDelete("page", updates.page === 1 ? undefined : String(updates.page));
          }
          if (updates.pageSize !== undefined) {
            setOrDelete(
              "pageSize",
              updates.pageSize === defaultPageSize
                ? undefined
                : String(updates.pageSize),
            );
          }
          if (updates.search !== undefined) {
            setOrDelete("search", updates.search.trim() || undefined);
          }
          if (updates.sortBy !== undefined) {
            setOrDelete(
              "sortBy",
              updates.sortBy === defaultSortBy ? undefined : updates.sortBy,
            );
          }
          if (updates.sortDir !== undefined) {
            setOrDelete(
              "sortDir",
              updates.sortDir === defaultSortDir ? undefined : updates.sortDir,
            );
          }
          if (updates.filter) {
            const key = keyFor(updates.filter.param);
            next.delete(key);
            const values = Array.isArray(updates.filter.value)
              ? updates.filter.value
              : [updates.filter.value];
            for (const value of values) {
              if (value) next.append(key, value);
            }
          }

          return next.toString() === current.toString() ? current : next;
        },
        { replace: true },
      );
    },
    [defaultPageSize, defaultSortBy, defaultSortDir, keyFor, setSearchParams],
  );

  const pageSizeChoices = useMemo(() => {
    const choices = new Set(
      pageSizeOptions.filter(
        (value) => Number.isSafeInteger(value) && value > 0,
      ),
    );
    choices.add(query.pageSize);
    return [...choices].sort((left, right) => left - right);
  }, [pageSizeOptions, query.pageSize]);

  const totalPages = Math.max(1, Math.ceil(totalCount / query.pageSize));
  const firstItem = totalCount === 0 ? 0 : (query.page - 1) * query.pageSize + 1;
  const lastItem = Math.min(query.page * query.pageSize, totalCount);
  const hasActions = actions.length > 0;

  return (
    <div className="server-data-table">
      <div className="server-data-table__toolbar">
        <DebouncedSearchInput
          key={query.search}
          value={query.search}
          label={searchLabel}
          placeholder={searchPlaceholder}
          debounceMs={searchDebounceMs}
          onCommit={(search) => updateUrl({ search, page: 1 })}
        />

        {filters.map((filter) => {
          const value = query.filters[filter.param] ?? (filter.multiple ? [] : "");
          const selectedValues = Array.isArray(value) ? value : [value];
          return (
            <label className="server-data-table__filter" key={filter.param}>
              <span>{filter.label}</span>
              <select
                multiple={filter.multiple}
                value={selectedValues}
                onChange={(event) => {
                  const selected = filter.multiple
                    ? Array.from(event.currentTarget.selectedOptions, (option) => option.value)
                    : event.currentTarget.value;
                  updateUrl({
                    page: 1,
                    filter: { param: filter.param, value: selected },
                  });
                }}
              >
                {!filter.multiple && <option value="">All</option>}
                {filter.options.map((option) => (
                  <option value={option.value} key={option.value}>
                    {option.label}
                  </option>
                ))}
              </select>
            </label>
          );
        })}

        <label className="server-data-table__page-size">
          <span>Rows per page</span>
          <select
            value={query.pageSize}
            onChange={(event) =>
              updateUrl({ page: 1, pageSize: Number(event.target.value) })
            }
          >
            {pageSizeChoices.map((size) => (
              <option value={size} key={size}>
                {size}
              </option>
            ))}
          </select>
        </label>
      </div>

      {isLoading && (
        <p className="server-data-table__status" role="status">
          Loading records…
        </p>
      )}
      {error && (
        <div className="server-data-table__error" role="alert">
          <div>{error}</div>
          {onRetry && (
            <button type="button" onClick={onRetry} disabled={isLoading}>
              Retry
            </button>
          )}
        </div>
      )}

      <div className="server-data-table__scroll">
        <table className="data-table">
          <thead>
            <tr>
              {columns.map((column) => {
                const activeSort = column.sortBy === query.sortBy;
                return (
                  <th
                    key={String(column.key)}
                    scope="col"
                    aria-sort={
                      activeSort
                        ? query.sortDir === "asc"
                          ? "ascending"
                          : "descending"
                        : "none"
                    }
                  >
                    {column.sortBy ? (
                      <button
                        type="button"
                        className="data-table__sort-button"
                        disabled={isLoading}
                        onClick={() => {
                          const nextSortDir =
                            activeSort && query.sortDir === "asc" ? "desc" : "asc";
                          updateUrl({
                            page: 1,
                            sortBy: column.sortBy,
                            sortDir: nextSortDir,
                          });
                        }}
                      >
                        {column.header}
                        {activeSort ? (query.sortDir === "asc" ? " ↑" : " ↓") : ""}
                      </button>
                    ) : (
                      column.header
                    )}
                  </th>
                );
              })}
              {hasActions && <th scope="col">Actions</th>}
            </tr>
          </thead>
          <tbody>
            {data.length === 0 ? (
              <tr>
                <td colSpan={Math.max(columns.length + Number(hasActions), 1)}>
                  {isLoading ? "Loading records…" : error ? "Unable to load records." : emptyState}
                </td>
              </tr>
            ) : (
              data.map((row) => (
                <tr key={getRowKey(row)}>
                  {columns.map((column) => (
                    <td key={String(column.key)}>
                      {column.render
                        ? column.render(row)
                        : String(row[column.key] ?? "—")}
                    </td>
                  ))}
                  {hasActions && (
                    <td>
                      <div className="server-data-table__actions">
                        {actions
                          .filter((action) => action.canRun(row))
                          .map((action, index) => (
                            <button
                              type="button"
                              key={`${action.label}-${index}`}
                              onClick={() => action.onSelect(row)}
                              disabled={isLoading}
                            >
                              {action.label}
                            </button>
                          ))}
                      </div>
                    </td>
                  )}
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>

      <nav className="data-table__pagination" aria-label="Table pagination">
        <span>
          Showing {firstItem}-{lastItem} of {totalCount}
        </span>
        <button
          type="button"
          onClick={() => updateUrl({ page: query.page - 1 })}
          disabled={query.page <= 1 || isLoading}
        >
          Previous
        </button>
        <span>
          Page {query.page} of {totalPages}
        </span>
        <button
          type="button"
          onClick={() => updateUrl({ page: query.page + 1 })}
          disabled={query.page >= totalPages || isLoading}
        >
          Next
        </button>
      </nav>
    </div>
  );
}
