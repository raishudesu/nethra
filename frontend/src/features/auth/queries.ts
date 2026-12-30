import { useMutation } from "@tanstack/react-query";
import { useEndSession } from "@/components/providers";
import { api } from "@/lib/api";

export function useSignOut() {
  const endSession = useEndSession();
  return useMutation({
    mutationFn: () => api<void>("/auth/logout", { method: "POST" }),
    onSuccess: () => endSession("/login"),
  });
}
