import axios, { AxiosResponse, AxiosError } from 'axios';
import { toast } from 'react-toastify';
import { history } from '../..';
import { CreateSmurfRequest, Smurf } from '../models/smurf';
import { PaginatedResult } from '../models/pagination';
import { CreatePersonRequest, Person, PersonCorrection, PersonRelation, PersonSummary, PersonVersion, PersonVersionUpdate, RelationProfile } from '../models/person';
import { DataScope, RestorePurpose, DataCheckReport, NativeImportProblem, NativeImportReport } from '../models/encyclopedia';
import { Term, TermContent, TermRelation } from '../models/term';
import { Place, PlaceContent } from '../models/place';
import { Photo, PhotoAsset, PhotoContent, PhotoImportSource } from '../models/photo';
import { User, UserFormValues } from '../models/user';
import { store } from '../stores/store';

const sleep = (delay: number) => {
    return new Promise((resolve) => {
        setTimeout(resolve, delay)
    })
}

const currentAccountUrl = '/account';

axios.defaults.baseURL = process.env.REACT_APP_API_URL;

axios.interceptors.request.use(config => {
    const token = store.commonStore.token;
    if (token && config.headers) {
        config.headers.Authorization = `Bearer ${token}`;
    } 
    return config;
})

axios.interceptors.response.use(async response => {
    if (process.env.NODE_ENV === 'development') await sleep(1000);
    const pagination = response.headers['pagination'];
    if (pagination) {
        response.data = new PaginatedResult(response.data, JSON.parse(pagination));
        return response as AxiosResponse<PaginatedResult<any>>
    }
    return response;
}, (error: AxiosError) => {
    if (!error.response) {
        return Promise.reject(error);
    }
    const {data, status, config} = error.response;
    // Supplementary lookups have their own retry controls on the photo page.
    if (config.method === 'get' && config.url?.startsWith('/photoassets/') && (status === 404 || status === 500)) {
        return Promise.reject(error);
    }
    let data_as_any = data as any; // The instructor doesn't do this, but I couldn't get it to compile without casting
    switch (status) {
        case 400:
            if (typeof data === 'string') {
                toast.error(data);
            }
            if (config.method === 'get' && data_as_any?.errors?.hasOwnProperty('id')) {
                history.push('/not-found');
            }
            if (data_as_any.errors) {
                const modalStateErrors = [];
                for (const key in data_as_any.errors) {
                    if (data_as_any.errors[key]) {
                        modalStateErrors.push(data_as_any.errors[key])
                    }
                }
                throw modalStateErrors.flat();
            }
            break;
        case 401:
            if (config.method !== 'get' || config.url !== currentAccountUrl) {
                toast.error('unauthorized');
            }
            break;
        case 404:
            history.push('/not-found');
            break;
        case 500:
            if (config.url === "/photos/bulk/apply") break;
            store.commonStore.setServerError(data_as_any);
            history.push('/server-error');
            break;
    }
    return Promise.reject(error);
})

const responseBody = <T> (response: AxiosResponse<T>) => response.data;

const requests = {
    get: <T> (url: string) => axios.get<T>(url).then(responseBody),
    post: <T> (url: string, body: {}) => axios.post<T>(url, body).then(responseBody),
    put: <T> (url: string, body: {}) => axios.put<T>(url, body).then(responseBody),
    del: <T> (url: string) => axios.delete<T>(url).then(responseBody),
}

const Smurfs = {
    list: (params: URLSearchParams) =>
        axios.get<PaginatedResult<Smurf[]>>('/smurfs', { params }).then(responseBody),
    details: (id: string) => requests.get<Smurf>('/smurfs/' + id),
    create: (request: CreateSmurfRequest) => requests.post<void>('/smurfs', request),
    update: (id: string, request: CreateSmurfRequest) => requests.put<void>('/smurfs/' + id, request),
    delete: (id: string) => requests.del<void>('/smurfs/' + id)
};

const Terms = {
    deleteRelation: (id: string) => requests.del<void>(`/terms/relations/${id}`),
    relations: (id: string, knownAt: string, pageNumber: number) =>
        axios.get<PaginatedResult<TermRelation[]>>(`/terms/${id}/relations`, {
            params: { knownAt, pageNumber }
        }).then(responseBody),
    createRelation: (profile: { description: string; subjectTermId: string; objectTermId: string }) =>
        requests.post<{ id: string; archiveId: string }>('/terms/relations', profile),
    reviseRelation: (id: string, profile: { description: string; expectedArchiveId: string }) =>
        requests.post<{ id: string; archiveId: string }>(`/terms/relations/${id}/versions`, profile),

    list: (params: URLSearchParams) =>
        axios.get<PaginatedResult<Term[]>>('/terms', { params }).then(responseBody),
    details: (id: string, knownAt?: string) =>
        axios.get<Term>(`/terms/${id}`, { params: { knownAt } }).then(responseBody),
    create: (content: TermContent) => requests.post<{ id: string }>('/terms', content),
    update: (id: string, content: TermContent & { expectedArchiveId: string }) =>
        requests.post<{ id: string; archiveId: string }>(`/terms/${id}/versions`, content),
    delete: (id: string) => requests.del<void>(`/terms/${id}`)
};

const Places = {
    list: (params: URLSearchParams) =>
        axios.get<PaginatedResult<Place[]>>('/places', { params }).then(responseBody),
    details: (id: string, knownAt?: string) =>
        axios.get<Place>(`/places/${id}`, { params: { knownAt } }).then(responseBody),
    create: (content: PlaceContent) => requests.post<{ id: string }>('/places', content),
    update: (id: string, content: PlaceContent & { expectedArchiveId: string }) =>
        requests.post<{ id: string; archiveId: string }>(`/places/${id}/versions`, content),
    delete: (id: string) => requests.del<void>(`/places/${id}`)
};

const Photos = {
    folders: (knownAt: string) => axios.get<import("../models/photo").PhotoFolder[]>("/photos/folders",
        { params: knownAt ? { knownAt } : {} }).then(responseBody),
    preview: (batch: object) => requests.post<import("../models/photo").PhotoReview>("/photos/bulk/preview", batch),
    apply: (batch: object) => requests.post<{ archives: string[] }>("/photos/bulk/apply", batch),
    asset: (id: string) => requests.get<PhotoAsset>(`/photoassets/${encodeURIComponent(id)}`),
    sources: (id: string) => requests.get<PhotoImportSource[]>(`/photoassets/${encodeURIComponent(id)}/sources`),
    list: (params: URLSearchParams) =>
        axios.get<PaginatedResult<Photo[]>>('/photos', { params }).then(responseBody),
    details: (id: string, knownAt?: string) =>
        axios.get<Photo>(`/photos/${id}`, { params: { knownAt } }).then(responseBody),
    create: (content: PhotoContent) => requests.post<{ id: string }>('/photos', content),
    update: (id: string, content: PhotoContent & { expectedArchiveId: string }) =>
        requests.post<{ id: string; archiveId: string }>(`/photos/${id}/versions`, content),
    delete: (id: string) => requests.del<void>(`/photos/${id}`)
};

const People = {
    deleteRelation: (id: string) => requests.del<void>(`/people/relations/${id}`),
    relations: (id: string, validOn: string, knownAt: string, pageNumber: number) =>
        axios.get<PaginatedResult<PersonRelation[]>>(`/people/${id}/relations`, {
            params: { validOn, knownAt, pageNumber }
        }).then(responseBody),
    createRelation: (profile: RelationProfile & { subjectPersonId: string; objectPersonId: string }) =>
        requests.post<{ id: string; archiveId: string }>('/people/relations', profile),
    reviseRelation: (id: string, profile: RelationProfile & { expectedArchiveId: string }) =>
        requests.post<{ id: string; archiveId: string }>(`/people/relations/${id}/versions`, profile),
    delete: (id: string) => requests.del<void>(`/people/${id}`),
    create: (profile: CreatePersonRequest) => requests.post<{ id: string }>('/people', profile),
    list: (params: URLSearchParams) =>
        axios.get<PaginatedResult<PersonSummary[]>>('/people', { params }).then(responseBody),
    details: (id: string, validOn: string, knownAt?: string) =>
        axios.get<Person>('/people/' + id, {
            params: { validOn, knownAt },
            validateStatus: status => (status >= 200 && status < 300) || status === 404
        }).then(response => response.status === 404 ? null : response.data),
    versions: (id: string, knownAt?: string, allowMissing = false) =>
        axios.get<PersonVersion[]>(`/people/${id}/versions`, {
            params: { knownAt },
            validateStatus: status => (status >= 200 && status < 300) || (allowMissing && status === 404)
        }).then(response => response.status === 404 ? [] : response.data),
    recordChange: (id: string, profile: PersonVersionUpdate) => requests.post<{ id: string; archiveId: string }>(
        `/people/${id}/versions`, profile),
    correctHistory: (id: string, profile: PersonCorrection) => requests.post<{ id: string; archiveId: string }>(
        `/people/${id}/versions/retroactive`, profile)
};

const Encyclopedia = {
    clear: (scope: DataScope) => requests.del<void>(`/encyclopedia/clear/${scope}`),
    check: (scope: DataScope) =>
        axios.get<DataCheckReport>('/encyclopedia/check', { params: { scope } }).then(responseBody),
    exportJson: (scope: DataScope) =>
        axios.get<Blob>('/encyclopedia/export', { params: { scope }, responseType: 'blob' }).then(responseBody),
    importJson: (file: File, dryRun: boolean, scope: DataScope, purpose?: RestorePurpose) =>
        axios.post<NativeImportReport | NativeImportProblem>('/encyclopedia/import', file, {
            params: { dryRun, scope, purpose },
            headers: { 'Content-Type': 'application/json' },
            validateStatus: status => status === 200 || status === 400 || status === 409
        }).then(responseBody)
};

const Account = {
    current: () => requests.get<User>(currentAccountUrl),
    login: (user: UserFormValues) => requests.post<User>('/account/login', user),
    register: (user: UserFormValues) => requests.post<User>('/account/register', user),
}

const agent = {
    Smurfs,
    People,
    Terms,
    Places,
    Photos,
    Encyclopedia,
    Account
};

export default agent;
