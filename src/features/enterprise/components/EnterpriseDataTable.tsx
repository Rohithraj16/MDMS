import type { ReactNode } from "react";
import "../../../shared/components/DataTable.css";

export interface EnterpriseDataTableColumn<T extends object> {
  key: keyof T;
  id?: string;
  header: string;
  sortBy?: string;
  width?: string;
  align?: "left" | "center" | "right";
  className?: string;
  render?: (row: T) => ReactNode;
}

interface EnterpriseDataTableProps<T extends object> {
  data: T[];
  columns: EnterpriseDataTableColumn<T>[];
  getRowKey: (row: T) => string;
  page: number;
  pageSize: number;
  totalCount: number;
  sortBy: string;
  sortDir: "asc" | "desc";
  isLoading?: boolean;
  onPageChange: (page: number) => void;
  onSortChange: (sortBy: string, sortDir: "asc" | "desc") => void;
}

export default function EnterpriseDataTable<T extends object>({
  data,
  columns,
  getRowKey,
  page,
  pageSize,
  totalCount,
  sortBy,
  sortDir,
  isLoading = false,
  onPageChange,
  onSortChange,
}: EnterpriseDataTableProps<T>) {
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const firstItem = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const lastItem = Math.min(page * pageSize, totalCount);

  return (
    <div className="data-table-container">
      <div className="data-table__wrap">
        <table className="data-table">
          <thead>
            <tr>
              {columns.map((column) => {
                const activeSort = column.sortBy === sortBy;
                return (
                  <th
                    key={String(column.id ?? column.key)}
                    scope="col"
                    className={column.className}
                    style={{ width: column.width, textAlign: column.align }}
                    aria-sort={
                      activeSort
                        ? sortDir === "asc"
                          ? "ascending"
                          : "descending"
                        : "none"
                    }
                  >
                    {column.sortBy ? (
                      <button
                        type="button"
                        className="data-table__sort-button"
                        onClick={() =>
                          onSortChange(
                            column.sortBy!,
                            activeSort && sortDir === "asc" ? "desc" : "asc",
                          )
                        }
                      >
                        {column.header}
                        {activeSort ? (sortDir === "asc" ? " ↑" : " ↓") : ""}
                      </button>
                    ) : (
                      column.header
                    )}
                  </th>
                );
              })}
            </tr>
          </thead>
          <tbody>
            {data.length === 0 ? (
              <tr>
                <td colSpan={Math.max(columns.length, 1)}>No records found.</td>
              </tr>
            ) : (
              data.map((row) => (
                <tr key={getRowKey(row)}>
                  {columns.map((column) => {
                    const rawText = column.render ? undefined : String(row[column.key] ?? "—");
                    return (
                      <td
                        key={String(column.id ?? column.key)}
                        className={column.className}
                        style={{ width: column.width, textAlign: column.align }}
                        title={rawText}
                      >
                        {column.render ? column.render(row) : rawText}
                      </td>
                    );
                  })}
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
      {totalCount > 0 && (
        <nav className="data-table__pagination" aria-label="Table pagination">
          <span>
            Showing {firstItem}-{lastItem} of {totalCount}
          </span>
          <button
            type="button"
            onClick={() => onPageChange(page - 1)}
            disabled={page <= 1 || isLoading}
          >
            Previous
          </button>
          <span>
            Page {page} of {totalPages}
          </span>
          <button
            type="button"
            onClick={() => onPageChange(page + 1)}
            disabled={page >= totalPages || isLoading}
          >
            Next
          </button>
        </nav>
      )}
    </div>
  );
}
