"use client";

import { Handle, Position, ReactFlow, useReactFlow, type BuiltInEdge, type Node, type NodeProps, type ReactFlowInstance } from "@xyflow/react";
import "@xyflow/react/dist/base.css";
import Link from "next/link";
import { useLayoutEffect, useMemo, useRef, useState, type FocusEvent } from "react";
import type { Device } from "@/lib/types";
import { deviceName, effectiveType } from "../devices/device";
import { StatusLabel, TrustLabel, TypeLabel } from "../devices/labels";
import { CARD, columnsFor, EDGE_OFFSET, placeDevices, READABLE_ZOOM, ROW_HEIGHT } from "./layout";

type CardNode = Node<{ device: Device | undefined; gatewayIp: string | undefined; central: boolean }, "card">;

// Lines end at handles. These have no size, so a line touches the edge of its card.
const handleStyle = { width: 0, height: 0, minWidth: 0, minHeight: 0 };

const cardStyle = "flex h-full flex-col justify-center rounded-[3px] bg-panel px-2.5 text-[0.8125rem] leading-snug";

function Card(props: NodeProps<CardNode>) {
  const type = props.data.central ? "source" : "target";
  return (
    <>
      <Handle id="top" type={type} position={Position.Top} style={handleStyle} />
      <CardFace {...props} />
      <Handle id="bottom" type={type} position={Position.Bottom} style={handleStyle} />
    </>
  );
}

function CardFace({ data: { device, gatewayIp, central }, positionAbsoluteX, positionAbsoluteY }: NodeProps<CardNode>) {
  const flow = useReactFlow();
  if (!device) {
    return (
      <div className={`${cardStyle} border-2 border-dashed border-control`}>
        <span className="font-semibold">Gateway</span>
        <span className="font-mono">{gatewayIp ?? "Address not known"}</span>
        <span className="text-dim">Not found by a scan yet</span>
      </div>
    );
  }

  // Tab can reach a card outside the visible part of the map. React Flow only follows focus on its own wrapper.
  const showFocused = ({ currentTarget }: FocusEvent<HTMLElement>) => {
    const map = currentTarget.closest(".react-flow");
    if (!map || !currentTarget.matches(":focus-visible")) return;
    const { x, y, zoom } = flow.getViewport();
    const left = positionAbsoluteX * zoom + x;
    const top = positionAbsoluteY * zoom + y;
    if (left < 0 || top < 0 || left + CARD.width * zoom > map.clientWidth || top + CARD.height * zoom > map.clientHeight) {
      void flow.setCenter(positionAbsoluteX + CARD.width / 2, positionAbsoluteY + CARD.height / 2, { zoom });
    }
  };

  const name = deviceName(device);
  return (
    <Link
      href={`/devices/${device.id}`} title={name} draggable={false} onFocus={showFocused}
      className={`${cardStyle} pointer-events-auto hover:border-accent ${
        central ? "border-2 border-accent" : device.status === "Online" ? "border border-control" : "border border-dashed border-control"
      }`}
    >
      <span className="truncate font-semibold">{name}</span>
      <span className="flex gap-1.5 whitespace-nowrap">
        <span className="font-mono">{device.ipAddress ?? "No IP"}</span>
        {central && <span>Gateway</span>}
      </span>
      <span className="truncate">{effectiveType(device) ? <TypeLabel device={device} /> : <span className="text-dim">Type not set</span>}</span>
      <span className="flex justify-between gap-1 text-xs whitespace-nowrap">
        <StatusLabel status={device.status} />
        <span>Trust: <TrustLabel trust={device.trustStatus} /></span>
      </span>
    </Link>
  );
}

const nodeTypes = { card: Card };
const GATEWAY = "gateway";

function toNode(id: string, x: number, y: number, data: CardNode["data"]): CardNode {
  return {
    id, type: "card", data, position: { x: x - CARD.width / 2, y: y - CARD.height / 2 },
    // Without "measured", React Flow forgets the handles on every refetch and the lines vanish.
    ...CARD, measured: CARD,
    domAttributes: { "aria-roledescription": undefined },
  };
}

function Flow({ devices, gatewayIp, columns }: { devices: Device[]; gatewayIp: string | undefined; columns: number }) {
  const [flow, setFlow] = useState<ReactFlowInstance<CardNode, BuiltInEdge> | null>(null);
  const { nodes, edges, height } = useMemo(() => {
    const { gateway, placed } = placeDevices(devices, columns);
    const nodes = [
      toNode(GATEWAY, 0, 0, { device: gateway, gatewayIp, central: true }),
      ...placed.map(({ device, x, y }) => toNode(device.id, x, y, { device, gatewayIp, central: false })),
    ].sort((a, b) => a.position.y - b.position.y || a.position.x - b.position.x); // Tab order follows reading order.
    const edges = placed.map(({ device, y }): BuiltInEdge => ({
      id: device.id, source: GATEWAY, target: device.id, type: "smoothstep",
      sourceHandle: y > 0 ? "bottom" : "top", targetHandle: y > 0 ? "top" : "bottom",
      pathOptions: { offset: EDGE_OFFSET, stepPosition: 1 },
      domAttributes: { "aria-hidden": true },
    }));
    const rows = Math.max(...placed.map(({ y }) => Math.abs(y) / ROW_HEIGHT), 0) * 2 + 1;
    return { nodes, edges, height: rows * ROW_HEIGHT + 40 };
  }, [devices, gatewayIp, columns]);

  return (
    <>
      <div className="flex flex-wrap gap-2 border-b border-line px-4 py-2.5">
        <button type="button" className="btn" onClick={() => flow?.zoomIn()}>Zoom in</button>
        <button type="button" className="btn" onClick={() => flow?.zoomOut()}>Zoom out</button>
        <button type="button" className="btn" onClick={() => flow?.fitView({ padding: "12px", maxZoom: 1 })}>Show all</button>
      </div>
      <div style={{ height: `min(65svh, ${height}px)` }} className="min-h-72">
        <ReactFlow
          nodes={nodes} edges={edges} nodeTypes={nodeTypes} onInit={setFlow}
          fitView fitViewOptions={{ padding: "12px", minZoom: READABLE_ZOOM, maxZoom: 1 }} minZoom={0.15}
          nodesDraggable={false} nodesConnectable={false} nodesFocusable={false} edgesFocusable={false} elementsSelectable={false}
          disableKeyboardA11y zoomOnScroll={false} preventScrolling={false}
          className="[--xy-background-color:transparent] [--xy-edge-stroke:var(--control)] [--xy-edge-stroke-width:1.5]"
        />
      </div>
    </>
  );
}

export default function TopologyMap({ devices, gatewayIp }: { devices: Device[]; gatewayIp: string | undefined }) {
  const box = useRef<HTMLDivElement>(null);
  const [columns, setColumns] = useState<number>();

  useLayoutEffect(() => {
    const element = box.current!;
    const measure = () => setColumns(columnsFor(element.clientWidth));
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  // A new column count moves every card, so the map starts again with a fitting view.
  return <div ref={box}>{columns && <Flow key={columns} devices={devices} gatewayIp={gatewayIp} columns={columns} />}</div>;
}
