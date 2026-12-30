export function ipToNumber(ip: string): number {
  return ip.split(".").reduce((total, octet) => total * 256 + Number(octet), 0);
}

export function subnetRange(cidr: string): { start: number; size: number } {
  const [address, prefix] = cidr.split("/");
  return { start: ipToNumber(address), size: 2 ** (32 - Number(prefix)) };
}
