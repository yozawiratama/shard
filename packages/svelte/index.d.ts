import type {Component,Snippet} from 'svelte';
export interface Field {name:string;type:'text'|'number'|'checkbox'|'textarea'|'email'|'url'|'date'|'unsupported';required:boolean;maxLength?:number|null;label:string;min?:string|null;max?:string|null}
export interface Column<T=Record<string,unknown>> {key:Extract<keyof T,string>;label:string;sortable?:boolean}
export const SchemaForm:Component<{action:ActionRef<any>;values?:Record<string,unknown>;hidden?:Record<string,unknown>;routeArgs?:Record<string,string|number>;submitLabel?:string;resetOnSuccess?:boolean;field?:Snippet<[{field:Field;value:unknown;error?:string;id:string;pending:boolean}]>;onresult?:(result:ActionResult)=>void;[attribute:string]:unknown}>;
export const Table:Component<{rows:any[];columns:Column<any>[];rowKey?:string;pageSize?:number;searchable?:boolean;empty?:string;caption?:string;cell?:Snippet<[{row:any;column:Column<any>;value:unknown}]>}>;
export const ResourcePage:Component<{title:string;description?:string;rows:any[];columns:Column<any>[];create?:ActionRef<any>;canCreate?:boolean;createLabel?:string;rowKey?:string;pageSize?:number;cell?:Snippet<[{row:any;column:Column<any>;value:unknown}]>;field?:Snippet<[{field:Field;value:unknown;error?:string;id:string;pending:boolean}]>;toolbar?:Snippet;children?:Snippet}>;
export interface ActionRef<T=Record<string,unknown>> {key:string;route:string;name:string;fields:Field[];readonly __input?:T}
export interface ActionResult {ok:boolean;kind:string;status?:number;url?:string;errors?:Record<string,string>;refreshFailed?:boolean}
export const Form:Component<{action:ActionRef<any>|string;routeArgs?:Record<string,string|number>;resetOnSuccess?:boolean;enhance?:boolean;children?:Snippet<[{errors:Record<string,string>;pending:boolean}]>;onresult?:(result:ActionResult)=>void;[attribute:string]:unknown}>;
export function invoke<T>(action:ActionRef<T>,input:T,args?:Record<string,string|number>):Promise<ActionResult>;
export function bindActions<T extends Record<string,ActionRef<any>>>(refs:T):{[K in keyof T]:(input:T[K] extends ActionRef<infer I>?I:never,args?:Record<string,string|number>)=>Promise<ActionResult>};
export function activateUpdate():void;
export function createOfflineStore(accountScope:string):{get(key:string):Promise<unknown>;set(key:string,value:unknown):Promise<void>;remove(key:string):Promise<void>;clear():Promise<void>};
