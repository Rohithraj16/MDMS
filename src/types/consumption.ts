export type ConsumptionRange = "day" | "week" | "month" | "year";
export type ConsumptionScope = "user" | "zone" | "enterprise";

export interface ConsumptionPointDto {
  label: string;
  valueKwh: number;
}
