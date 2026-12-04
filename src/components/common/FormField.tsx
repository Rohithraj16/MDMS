import type { ComponentProps } from "react";
import Input from "../../shared/components/Input";

type FormFieldProps = ComponentProps<typeof Input>;

export function FormField(props: FormFieldProps) {
  return <Input {...props} />;
}

export default FormField;
