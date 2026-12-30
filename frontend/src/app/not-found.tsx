import Link from "next/link";

export default function NotFound() {
  return (
    <main className="mx-auto max-w-7xl px-4 py-5">
      <h1 className="text-xl font-semibold">Page not found</h1>
      <p className="mt-2"><Link href="/overview" className="link">Go to the overview</Link></p>
    </main>
  );
}
